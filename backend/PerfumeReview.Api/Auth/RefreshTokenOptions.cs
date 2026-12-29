namespace PerfumeReview.Api.Auth;

// Refresh Token の設定（appsettings.json の "RefreshToken" セクション）。
// Refresh Token は JWT ではないので、JwtOptions とは分ける（ADR0006）
public class RefreshTokenOptions
{
    public const string SectionName = "RefreshToken";

    // 1つのトークンの有効期限（日）。更新するたびに、新しいトークンはこの日数で作る（スライディング）
    public int LifetimeDays { get; init; } = 7;

    // 系列の有効期限（日）。系列で最初のログインから数え、更新しても延びない
    public int FamilyLifetimeDays { get; init; } = 30;
}
