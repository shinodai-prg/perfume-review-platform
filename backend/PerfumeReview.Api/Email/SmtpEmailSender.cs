// MailKit5から、MimeMessage を渡す SendAsync は MailKit 名前空間の拡張メソッドになったので、この using が要る
using MailKit;
using MailKit.Net.Smtp;
using Microsoft.Extensions.Options;
using MimeKit;
using MimeKit.Text;

namespace PerfumeReview.Api.Email;

// SMTP でメールを送る本物の部品。ライブラリは MailKit（.NET 標準の System.Net.Mail.SmtpClient は、
// 公式ドキュメントで新しく作るものには勧めないとされているため。ADR0008）。
// 送るたびに接続して切断するので状態を持たず、アプリ全体で1つ（Singleton）にする
public class SmtpEmailSender : IEmailSender
{
    private readonly SmtpOptions _options;

    public SmtpEmailSender(IOptions<SmtpOptions> options) => _options = options.Value;

    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        // MimeMessage（MimeKit のメールの型）を作り、送信元・宛先・件名・本文を入れる。
        // 送信元は設定の表示名とアドレス。本文はテキストだけ（TextPart）
        var mime = new MimeMessage();
        mime.From.Add(new MailboxAddress(_options.FromName, _options.FromAddress));
        mime.To.Add(MailboxAddress.Parse(message.To));
        mime.Subject = message.Subject;
        mime.Body = new TextPart(TextFormat.Plain) { Text = message.TextBody };

        // 接続 → 送信 → 切断する。client はメソッドを抜けるときに片付ける（using var）。
        // 接続では、設定の暗号化のしかたを必ず渡す。省くと MailKit の既定の Auto になり、
        // サーバーが暗号化に対応していないときに、暗号化なしで送ってしまう（ADR0008）
        using var client = new SmtpClient();
        await client.ConnectAsync(_options.Host, _options.Port, _options.SecureSocketOptions, cancellationToken);
        await client.SendAsync(mime, cancellationToken);
        await client.DisconnectAsync(true, cancellationToken);
    }
}
