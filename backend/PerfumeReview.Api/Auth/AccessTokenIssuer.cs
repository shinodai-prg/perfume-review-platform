using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace PerfumeReview.Api.Auth;

// Access Token（JWT）を発行する。クレームは sub・exp・iat・nbf・iss・aud の6つで、
// メールアドレスと表示名は入れない（JWT の中身は誰でも読めるため。ADR0005）
public class AccessTokenIssuer
{
    private readonly JwtOptions _options;
    private readonly TimeProvider _timeProvider;

    // 今の時刻は TimeProvider から取る（テストで時刻を差し替えられるようにするため）
    public AccessTokenIssuer(IOptions<JwtOptions> options, TimeProvider timeProvider)
    {
        _options = options.Value;
        _timeProvider = timeProvider;
    }

    // Access Token の有効期限
    public TimeSpan Lifetime => TimeSpan.FromMinutes(_options.AccessTokenLifetimeMinutes);

    // userId のユーザーの Access Token を発行し、JWT の文字列（ヘッダー.ペイロード.署名）を返す。
    // 使うのはIDだけなので、User ではなくIDを受け取る（Refresh Token での更新では、User を読み込まずに発行できる）
    public string Issue(long userId)
    {
        DateTime now = _timeProvider.GetUtcNow().UtcDateTime;
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = _options.Issuer,
            Audience = _options.Audience,
            // sub は JWT の仕様（RFC7519）で文字列と決まっているので、ToString() で渡す
            Subject = new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Sub, userId.ToString())]),
            IssuedAt = now,
            NotBefore = now,
            Expires = now + Lifetime,
            // 鍵は Program.cs の長さのチェックと同じく UTF-8 でバイトにする。HS256 は ADR0005 で決めたもの
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.SigningKey)),
                SecurityAlgorithms.HmacSha256),
        };
        return new JsonWebTokenHandler().CreateToken(descriptor);
    }
}
