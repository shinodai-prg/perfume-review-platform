using System.Security.Cryptography;
using System.Text;

namespace PerfumeReview.Api.Auth;

// Have I Been Pwned の Pwned Passwords API で、パスワードが漏えい済みかを確かめる（ADR0007）。
// パスワードそのものもハッシュの全体も送らず、SHA-1 ハッシュの先頭5文字だけを送る（k-匿名性）。
// HttpClient は Program.cs の AddHttpClient で、接続先（BaseAddress）を設定したものを受け取る
public class HibpPasswordChecker : IBreachedPasswordChecker
{
    private readonly HttpClient _httpClient;

    public HibpPasswordChecker(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<BreachCheckResult> CheckAsync(string password, CancellationToken cancellationToken = default)
    {
        // パスワード（UTF-8）の SHA-1 ハッシュを、16進数40文字の大文字にする。
        // SHA-1 は保存のためではなく、HIBP の一覧の形式に合わせるためだけに使う
        var hash = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(password)));

        // 先頭5文字だけを送り、残り35文字は手元で探すのに使う
        var prefix = hash[..5];
        var suffix = hash[5..];

        // ヘッダーをこのリクエストにだけ足したいので、GetAsync ではなく、リクエストを自分で組み立てて送る
        using var request = new HttpRequestMessage(HttpMethod.Get, $"range/{prefix}");

        // 回数0の偽の行を足してもらい、応答の大きさから先頭5文字を推測されにくくする（ADR0007）。
        // 偽の行は下の「回数が1以上なら」で載っていない扱いになるので、この2つは組で意味を持つ
        request.Headers.Add("Add-Padding", "true");

        // HIBP とやりとりする部分だけを try で囲む。ここで確かめられなかったら Unavailable を返し、
        // どう扱うか（fail-open）は呼び出す側に任せる。
        // 本文を読む下の処理は囲まない（そこで起きる例外は HIBP の障害ではなく、こちらの不具合なので隠さない）
        string body;
        try
        {
            using var response = await _httpClient.SendAsync(request, cancellationToken);

            // 503 などのときは、本文が一覧ではないので読まずに止める
            if (!response.IsSuccessStatusCode)
            {
                return BreachCheckResult.Unavailable;
            }

            body = await response.Content.ReadAsStringAsync(cancellationToken);
        }
        // 接続できない、名前解決できない、途中で切れた、など
        catch (HttpRequestException)
        {
            return BreachCheckResult.Unavailable;
        }
        // HttpClient.Timeout（3秒）を過ぎた。.NET 5 以降は、中に TimeoutException が入っているので見分けられる。
        // 呼び出し元がキャンセルしたとき（中は TimeoutException ではない）は、HIBP の障害ではないので捕まえずに外へ出す
        catch (TaskCanceledException ex) when (ex.InnerException is TimeoutException)
        {
            return BreachCheckResult.Unavailable;
        }

        foreach (var line in body.Split("\r\n"))
        {
            var parts = line.Split(':');

            if (parts[0] == suffix && int.Parse(parts[1]) > 0)
            {
                return BreachCheckResult.Breached;
            }
        }

        return BreachCheckResult.NotBreached;
    }
}
