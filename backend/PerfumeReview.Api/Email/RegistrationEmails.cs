namespace PerfumeReview.Api.Email;

// 登録のときに送るメールの文面（ADR0008）。
// 未登録なら確認コードを、登録済みなら「すでに登録されています」を送る。
// API の応答はどちらも同じ 202 なので、登録済みかどうかを知れるのは、メールを読めるアドレスの持ち主だけ
public static class RegistrationEmails
{
    // 確認コードのメール
    public static EmailMessage VerificationCode(string to, string code, TimeSpan lifetime)
        => new(
            to,
            "【Perfume Review】確認コード",
            $"""
            Perfume Review へのご登録ありがとうございます。
            下の確認コードを入力して、登録を済ませてください。

            確認コード：{code}

            このコードは{lifetime.TotalMinutes}分間有効です。
            新しく登録し直すと、このコードは使えなくなります。
            心当たりがない場合は、このメールを破棄してください。
            """);

    // すでに登録されているメールアドレスに送るメール
    public static EmailMessage AlreadyRegistered(string to)
        => new(
            to,
            "【Perfume Review】このメールアドレスは登録済みです",
            """
            このメールアドレスで、Perfume Review への登録の手続きがありました。
            このメールアドレスはすでに登録されているので、新しく登録する必要はありません。
            ログイン画面からログインしてください。

            心当たりがない場合は、このメールを破棄してください。アカウントには何も変更は加えられていません。
            """);
}
