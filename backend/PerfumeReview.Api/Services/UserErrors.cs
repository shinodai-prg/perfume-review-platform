using PerfumeReview.Api.Common;

namespace PerfumeReview.Api.Services;

// ユーザーまわりの想定内の失敗の一覧
public static class UserErrors
{
    // 確認コードで登録を済ませられなかった（ADR0008）。
    // 確認前の登録が無い・コードが違う・期限切れ・試した回数が上限、のどれに当たったかは区別しない。
    // 区別すると、「確認前の登録が無い」から、そのメールアドレスが登録済みだと分かってしまう
    // （登録済みのメールアドレスでは、確認前の登録を作らないため）
    public static readonly Error InvalidVerificationCode =
        new("invalid_verification_code",
            "確認コードが正しくないか、使えなくなっています。もう一度入力するか、登録からやり直して新しいコードを受け取ってください。",
            ErrorType.Invalid);

    // パスワードが漏えい済みパスワードの一覧に載っている（ADR0007）。
    // NIST の求めにあわせて、断った理由と、選び直すときの案内を伝える。回数は伝えない
    public static readonly Error PasswordBreached =
        new("password_breached",
            "このパスワードは過去に漏えいしたデータに含まれているため使えません。推測されにくい、ほかで使っていない言葉の組み合わせにしてください。",
            ErrorType.Invalid);

    // ログインで、メールアドレスかパスワードが違う。
    // どちらが違ったかは区別しない（区別すると、メールアドレスが登録済みかどうかが分かってしまうため）
    public static readonly Error InvalidCredentials =
        new("invalid_credentials", "メールアドレスかパスワードが違います。", ErrorType.Unauthorized);

    // Refresh Token が見つからない・使えなくなっている・期限が切れている。
    // どれに当たったかは区別しない（区別しても、クライアントがすることは「ログインし直す」で同じため）
    public static readonly Error InvalidRefreshToken =
        new("invalid_refresh_token", "Refresh Token が正しくないか、期限が切れています。ログインし直してください。", ErrorType.Unauthorized);

    // トークンは正しいが、そのユーザーが存在しない
    public static readonly Error UserNotFound =
        new("user_not_found", "ユーザーが見つかりません。", ErrorType.NotFound);
}
