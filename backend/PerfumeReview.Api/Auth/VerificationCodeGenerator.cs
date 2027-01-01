using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace PerfumeReview.Api.Auth;

// 確認コード（6桁の数字）を作り、DB に保存する形（HMAC-SHA256）にする（ADR0008）。
// コードそのものはメールで送るだけで、DB には保存しない
public class VerificationCodeGenerator
{
    // コードの桁数
    public const int CodeLength = 6;

    private readonly VerificationCodeOptions _options;

    // HMAC の鍵のバイト列。JWT の鍵と同じく、設定の文字列を UTF-8 でバイトにする
    private readonly byte[] _key;

    public VerificationCodeGenerator(IOptions<VerificationCodeOptions> options)
    {
        _options = options.Value;
        _key = Encoding.UTF8.GetBytes(_options.HmacKey);
    }

    // コードの有効期限
    public TimeSpan Lifetime => TimeSpan.FromMinutes(_options.LifetimeMinutes);

    // 1つのコードを試せる回数
    public int MaxAttempts => _options.MaxAttempts;

    // 新しい確認コード（000000〜999999 の6桁の文字列）を作る。メールで送るのはこの値で、DB には保存しない
    public string Generate()
    {
        // 推測できない乱数で 0〜999999 の数を1つ作る（GetInt32 の引数の 1_000_000 は含まない）
        var number = RandomNumberGenerator.GetInt32(1_000_000);
        // 先頭を0で埋めて6桁にする（7 → "000007"）。埋めないと、先頭が0のコードが6桁より短くなる
        var code = number.ToString("D6");
        return code;
    }

    // コードを、鍵を混ぜた HMAC-SHA256 にする。DB に保存するのも、届いたコードと比べるのも、この値
    public byte[] Hash(string code)
    {
        return HMACSHA256.HashData(_key, Encoding.UTF8.GetBytes(code));
    }

    // 届いたコードが、保存しておいたハッシュと一致するか
    public bool Matches(string code, byte[] expectedHash)
    {
        // 保存するときと同じ Hash で、届いたコードもハッシュにする（作り方を1か所にまとめる）
        var hash = Hash(code);
        // == や SequenceEqual は、違うバイトが見つかった所で比べるのをやめるので、何バイト目まで合っていたかで時間が変わる。
        // FixedTimeEquals は、合っていても違っていても最後まで比べてから答える（タイミング攻撃の対策）
        return CryptographicOperations.FixedTimeEquals(hash, expectedHash);
    }
}
