using System.Net;
using PerfumeReview.Api.Auth;

namespace PerfumeReview.Api.IntegrationTests;

// HibpPasswordChecker の単体テスト（ADR0007）。DB も API の起動も使わない。
// 本物の HIBP は呼ばず、HttpClient のハンドラーを偽物にして、HIBP の応答をテストの中で作る
public class HibpPasswordCheckerTests
{
    // passwordpassword の SHA-1 は 476E251CC54B60534F68D0F614FCC67950151353（16進数40文字）。
    // 先頭5文字を送り、残り35文字を応答の中から探す
    private const string Password = "passwordpassword";
    private const string Prefix = "476E2";
    private const string Suffix = "51CC54B60534F68D0F614FCC67950151353";

    // 本物の HIBP の応答と同じく、行の区切りは CRLF（\r\n）にする
    private static string Body(params string[] lines) => string.Join("\r\n", lines);

    // 決まったステータスコードと本文を返す偽物の HIBP
    private static StubHttpMessageHandler Respond(HttpStatusCode status, string body = "") =>
        new((_, _) => Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) }));

    private static HibpPasswordChecker CreateChecker(HttpMessageHandler handler, TimeSpan? timeout = null)
    {
        // Program.cs の AddHttpClient と同じ接続先にする
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://api.pwnedpasswords.com/") };
        if (timeout != null)
        {
            httpClient.Timeout = timeout.Value;
        }
        return new HibpPasswordChecker(httpClient);
    }

    [Fact]
    public async Task ハッシュの先頭5文字だけをGETで送りパスワードもハッシュの残りも送らない()
    {
        // Arrange
        var handler = Respond(HttpStatusCode.OK, Body("0043927875ECA19FC158FED7FCAD0D57F35:13"));
        var checker = CreateChecker(handler);

        // Act
        await checker.CheckAsync(Password);

        // Assert：GET range/{先頭5文字} を送っている（16進数は大文字）
        var request = handler.LastRequest;
        Assert.NotNull(request);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal($"/range/{Prefix}", request.RequestUri!.AbsolutePath);

        // Assert：URL のどこにも、パスワードとハッシュの残りが入っていない（k-匿名性）
        var url = request.RequestUri.ToString();
        Assert.DoesNotContain(Password, url);
        Assert.DoesNotContain(Suffix, url, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Add_Paddingのヘッダーを付けて送る()
    {
        // Arrange
        var handler = Respond(HttpStatusCode.OK, Body("0043927875ECA19FC158FED7FCAD0D57F35:13"));
        var checker = CreateChecker(handler);

        // Act
        await checker.CheckAsync(Password);

        // Assert：応答の大きさから先頭5文字を推測されないように、偽の行を足してもらう（ADR0007）。
        // 偽の行は回数0なので、「回数が1以上なら断る」読み方と組で意味を持つ
        var request = handler.LastRequest;
        Assert.NotNull(request);
        Assert.True(request.Headers.TryGetValues("Add-Padding", out var values));
        Assert.Equal(["true"], values);
    }

    [Fact]
    public async Task 応答の中にハッシュの残りがあり回数が1以上ならBreachedを返す()
    {
        // Arrange：一致する行を途中に置く（行の終わりに \r が付いた行でも見つけられるか）
        var handler = Respond(HttpStatusCode.OK, Body(
            "0043927875ECA19FC158FED7FCAD0D57F35:13",
            $"{Suffix}:50572",
            "FFF0A9E9E1A5C9B6E0D0F5E7B3C8D2A1B4C:2"));
        var checker = CreateChecker(handler);

        // Act
        var result = await checker.CheckAsync(Password);

        // Assert
        Assert.Equal(BreachCheckResult.Breached, result);
    }

    [Fact]
    public async Task 応答の中にハッシュの残りが無ければNotBreachedを返す()
    {
        // Arrange：先頭5文字が同じ別のハッシュだけが返ってくる
        var handler = Respond(HttpStatusCode.OK, Body(
            "0043927875ECA19FC158FED7FCAD0D57F35:13",
            "0057645622E62F12E8BD5CED160E5B5405B:122"));
        var checker = CreateChecker(handler);

        // Act
        var result = await checker.CheckAsync(Password);

        // Assert
        Assert.Equal(BreachCheckResult.NotBreached, result);
    }

    [Fact]
    public async Task ハッシュの残りが一致しても回数が0ならNotBreachedを返す()
    {
        // Arrange：Add-Padding で足される水増しの行は、回数がいつも0（漏えいデータには出てきていない）
        var handler = Respond(HttpStatusCode.OK, Body(
            "0043927875ECA19FC158FED7FCAD0D57F35:13",
            $"{Suffix}:0"));
        var checker = CreateChecker(handler);

        // Act
        var result = await checker.CheckAsync(Password);

        // Assert
        Assert.Equal(BreachCheckResult.NotBreached, result);
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task 応答が200以外ならUnavailableを返す(HttpStatusCode status)
    {
        // Arrange
        var checker = CreateChecker(Respond(status));

        // Act
        var result = await checker.CheckAsync(Password);

        // Assert：例外を外に出さず、確かめられなかったことを返す
        Assert.Equal(BreachCheckResult.Unavailable, result);
    }

    [Fact]
    public async Task 通信エラーならUnavailableを返す()
    {
        // Arrange：名前解決や接続の失敗と同じく、HttpRequestException を投げる
        var handler = new StubHttpMessageHandler((_, _) => throw new HttpRequestException("接続できませんでした。"));
        var checker = CreateChecker(handler);

        // Act
        var result = await checker.CheckAsync(Password);

        // Assert
        Assert.Equal(BreachCheckResult.Unavailable, result);
    }

    [Fact]
    public async Task 応答がタイムアウトまでに返らなければUnavailableを返す()
    {
        // Arrange：HIBP がいつまでも応答しない（キャンセルされるまで待ち続ける）
        var handler = new StubHttpMessageHandler(async (_, cancellationToken) =>
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var checker = CreateChecker(handler, timeout: TimeSpan.FromMilliseconds(100));

        // Act
        var result = await checker.CheckAsync(Password);

        // Assert
        Assert.Equal(BreachCheckResult.Unavailable, result);
    }
}
