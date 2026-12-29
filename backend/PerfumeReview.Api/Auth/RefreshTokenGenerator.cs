using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace PerfumeReview.Api.Auth;

// Refresh Token の文字列を作り、DB に保存する形（SHA-256）にする（ADR0006）。
// Refresh Token は JWT ではなく、推測できない乱数をそのまま文字列にしたもの
public class RefreshTokenGenerator
{
    // 乱数のバイト数（256ビット）
    public const int TokenBytes = 32;

    private readonly RefreshTokenOptions _options;

    public RefreshTokenGenerator(IOptions<RefreshTokenOptions> options) => _options = options.Value;

    // 1つのトークンの有効期限
    public TimeSpan Lifetime => TimeSpan.FromDays(_options.LifetimeDays);

    // 系列の有効期限
    public TimeSpan FamilyLifetime => TimeSpan.FromDays(_options.FamilyLifetimeDays);

    // 新しい Refresh Token の文字列を作る。クライアントに渡すのはこの値で、DB には保存しない
    public string Generate()
    {
        return Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(TokenBytes));
    }

    // Refresh Token の文字列を SHA-256 にする。DB に保存するのも、届いたトークンを探すのも、この値
    public byte[] Hash(string token)
    {
        return SHA256.HashData(Encoding.UTF8.GetBytes(token));
    }
}
