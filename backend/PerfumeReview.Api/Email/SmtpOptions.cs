using MailKit.Security;

namespace PerfumeReview.Api.Email;

// SMTP の送り先の設定（appsettings.json の "Smtp" セクション。ADR0008）
public class SmtpOptions
{
    public const string SectionName = "Smtp";

    // SMTP サーバーのホスト名。開発では Mailpit（コンテナの外からは localhost、compose の中からは mailpit）
    public string Host { get; init; } = "";

    // SMTP サーバーのポート。587 は、送信用で STARTTLS を使うときのふつうの番号
    public int Port { get; init; } = 587;

    // 通信の暗号化のしかた。既定は StartTls で、サーバーが暗号化に対応していなければ送らずに例外になる。
    // MailKit の既定の Auto は、対応していなければ暗号化なしで送ってしまう（ダウングレード）ので使わない。
    // 暗号化に対応していない Mailpit に送る開発とテストだけ、None にする（ADR0008）
    public SecureSocketOptions SecureSocketOptions { get; init; } = SecureSocketOptions.StartTls;

    // 送信元のメールアドレスと、表示名
    public string FromAddress { get; init; } = "";
    public string FromName { get; init; } = "";
}
