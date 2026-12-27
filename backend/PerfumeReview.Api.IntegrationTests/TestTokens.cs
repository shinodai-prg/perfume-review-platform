using System.Text;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace PerfumeReview.Api.IntegrationTests;

// テストで、API を通さずに JWT を自分で作るための部品。
// 改ざん・期限切れ・別の鍵などの「正しくないトークン」を、API が弾くかを確かめるのに使う
public static class TestTokens
{
    // テスト用の appsettings.json と同じ発行元と宛先
    public const string Issuer = "perfume-review-api";
    public const string Audience = "perfume-review-api";

    // 指定した内容で、HS256 で署名した JWT を作る。signingKey が null なら署名しない（alg: none）
    public static string Create(
        long userId,
        string? signingKey,
        string issuer = Issuer,
        string audience = Audience,
        DateTime? issuedAt = null,
        DateTime? expires = null)
    {
        var now = DateTime.UtcNow;
        var iat = issuedAt ?? now;

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = audience,
            Claims = new Dictionary<string, object> { [JwtRegisteredClaimNames.Sub] = userId.ToString() },
            IssuedAt = iat,
            NotBefore = iat,
            Expires = expires ?? iat.AddMinutes(15),
            SigningCredentials = signingKey == null
                ? null
                : new SigningCredentials(
                    new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)), SecurityAlgorithms.HmacSha256),
        };

        return new JsonWebTokenHandler().CreateToken(descriptor);
    }

    // 署名はそのままで、ペイロードの sub だけを書き換えたトークンを作る（改ざん）
    public static string ReplaceSubject(string token, long newUserId)
    {
        var parts = token.Split('.');
        var payload = Base64UrlEncoder.Decode(parts[1]);
        var jwt = new JsonWebToken(token);
        var tampered = payload.Replace($"\"sub\":\"{jwt.Subject}\"", $"\"sub\":\"{newUserId}\"");

        // 書き換えられなかったら、テストの前提が崩れているので止める
        if (tampered == payload)
        {
            throw new InvalidOperationException("sub を書き換えられませんでした。");
        }

        return $"{parts[0]}.{Base64UrlEncoder.Encode(tampered)}.{parts[2]}";
    }
}
