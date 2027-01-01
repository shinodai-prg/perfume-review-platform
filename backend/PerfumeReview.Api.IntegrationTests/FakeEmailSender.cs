using System.Collections.Concurrent;
using PerfumeReview.Api.Email;

namespace PerfumeReview.Api.IntegrationTests;

// テスト用のメール送信の偽物。本物の SMTP には送らず、送ろうとしたメールを記録する。
// 登録のテストで、届いたコードを取り出すときに使う（ADR0008）
public class FakeEmailSender : IEmailSender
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
}
