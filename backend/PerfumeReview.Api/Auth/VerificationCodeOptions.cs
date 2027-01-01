namespace PerfumeReview.Api.Auth;

// 確認コードの設定（appsettings.json の "VerificationCode" セクション。ADR0008）。
// HMAC の鍵（HmacKey）は秘密なので appsettings.json には書かず、User Secrets / 環境変数で渡す（JWT の鍵と同じ）
public class VerificationCodeOptions
{
    public const string SectionName = "VerificationCode";

    // HMAC の鍵に求める最小のバイト数（HMAC-SHA256 なので256ビット = 32バイト。JWT の鍵と同じ）
    public const int MinHmacKeyBytes = 32;

    // コードの HMAC-SHA256 に混ぜる鍵。推測できないランダムな値にする。
    // JWT の署名の鍵とは別の値にする（片方が漏れても、もう片方は守られるように）
    public string HmacKey { get; init; } = "";

    // コードの有効期限（分）
    public int LifetimeMinutes { get; init; } = 10;

    // 1つのコードを試せる回数
    public int MaxAttempts { get; init; } = 5;
}
