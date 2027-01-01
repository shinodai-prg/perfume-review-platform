using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using PerfumeReview.Api.Email;

namespace PerfumeReview.Api.IntegrationTests;

// テスト用のメール送信の偽物。本物の SMTP には送らず、送ろうとしたメールを記録する。
// 登録のテストで、届いたコードを取り出すときに使う（ADR0008）
public partial class FakeEmailSender : IEmailSender
{
    // 同じテストクラスのテストから並行して呼ばれても壊れないように、スレッドセーフな入れ物にする
    private readonly ConcurrentQueue<EmailMessage> _sentMessages = new();

    // 送ろうとしたメール（古い順）
    public IReadOnlyCollection<EmailMessage> SentMessages => _sentMessages;

    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        _sentMessages.Enqueue(message);
        return Task.CompletedTask;
    }

    // そのメールアドレスに送ったメール（古い順）。宛先の大文字小文字の違いは同じとみなす
    public IReadOnlyList<EmailMessage> MessagesTo(string email)
        => _sentMessages.Where(m => string.Equals(m.To, email, StringComparison.OrdinalIgnoreCase)).ToList();

    // そのメールアドレスに最後に送った確認コード。コードのメールが無ければテストを失敗にする
    public string LatestCodeFor(string email)
    {
        var codes = MessagesTo(email)
            .Select(m => CodePattern().Match(m.TextBody))
            .Where(match => match.Success)
            .Select(match => match.Groups[1].Value)
            .ToList();

        Assert.NotEmpty(codes);
        return codes[^1];
    }

    // メールの本文の「確認コード：123456」から、6桁を取り出す
    [GeneratedRegex("確認コード：([0-9]{6})")]
    private static partial Regex CodePattern();
}
