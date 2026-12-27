namespace PerfumeReview.Api.Auth;

// JWT の発行と検証に使う設定（appsettings.json の "Jwt" セクション）。
// 署名の鍵（SigningKey）は秘密なので appsettings.json には書かず、User Secrets / 環境変数で渡す（ADR0005）
public class JwtOptions
{
    public const string SectionName = "Jwt";

    // 署名の鍵に求める最小のバイト数（HS256 なので256ビット = 32バイト）
    public const int MinSigningKeyBytes = 32;

    // 発行元（iss）。検証のときは、この値と一致するトークンだけを受け付ける
    public string Issuer { get; init; } = "";

    // 宛先（aud）。検証のときは、この値と一致するトークンだけを受け付ける
    public string Audience { get; init; } = "";

    // HS256 の署名の鍵。推測できないランダムな値にする
    public string SigningKey { get; init; } = "";

    // Access Token の有効期限（分）
    public int AccessTokenLifetimeMinutes { get; init; } = 15;
}
