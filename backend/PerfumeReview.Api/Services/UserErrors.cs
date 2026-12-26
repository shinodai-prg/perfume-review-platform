using PerfumeReview.Api.Common;

namespace PerfumeReview.Api.Services;

// ユーザーまわりの想定内の失敗の一覧
public static class UserErrors
{
    // 同じメールアドレスのユーザーがすでにいる（大文字小文字の違いは同じとみなす）。
    // 登録済みかどうかが外から分かってしまう（アカウントの列挙）点は、ADR0005 で分かったうえで選んだ
    public static readonly Error EmailDuplicated =
        new("user_email_duplicated", "このメールアドレスはすでに登録されています。", ErrorType.Conflict);
}
