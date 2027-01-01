namespace PerfumeReview.Api.Email;

// メールを送る部品（ADR0008）。Service はこの interface だけを知っていて、SMTP や MailKit のことは知らない。
// テストでは、送ったメールを記録する偽物に差し替える
public interface IEmailSender
{
    // メールを1通送る。送れなかったときは例外をそのまま外へ出す（どう扱うかは呼び出し側の Service が決める）
    Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default);
}
