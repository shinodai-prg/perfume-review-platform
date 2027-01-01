using System.Net.Http.Json;
using System.Text.Json;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using MailKit.Security;
using Microsoft.Extensions.Options;
using PerfumeReview.Api.Email;

namespace PerfumeReview.Api.IntegrationTests;

// SmtpEmailSender のテスト（ADR0008）。API の起動も DB も使わない。
// 使い捨ての Mailpit のコンテナに本物の SMTP で送り、Mailpit の API で届いた中身を確かめる
public class SmtpEmailSenderTests : IAsyncLifetime
{
    private const int SmtpPort = 1025;
    private const int ApiPort = 8025;

    // docker-compose.yml と同じイメージ（ここではまだ起動しない）。
    // Mailpit の API が応答するようになったら、起動が済んだとみなす
    private readonly IContainer _mailpit = new ContainerBuilder("axllent/mailpit:v1.35")
        .WithPortBinding(SmtpPort, assignRandomHostPort: true)
        .WithPortBinding(ApiPort, assignRandomHostPort: true)
        .WithWaitStrategy(Wait.ForUnixContainer()
            .UntilHttpRequestIsSucceeded(request => request.ForPort(ApiPort).ForPath("/livez")))
        .Build();

    // Mailpit の API（届いたメールの一覧と中身を返す）を呼ぶ HttpClient
    private HttpClient _mailpitApi = null!;

    public async Task InitializeAsync()
    {
        await _mailpit.StartAsync();
        _mailpitApi = new HttpClient
        {
            BaseAddress = new Uri($"http://{_mailpit.Hostname}:{_mailpit.GetMappedPublicPort(ApiPort)}/"),
        };
    }

    public async Task DisposeAsync()
    {
        _mailpitApi.Dispose();
        await _mailpit.DisposeAsync();
    }

    // Mailpit に送る SmtpEmailSender を作る。暗号化のしかたは、開発の設定と同じ None を既定にする
    private SmtpEmailSender CreateSender(SecureSocketOptions secureSocketOptions = SecureSocketOptions.None) =>
        new(Options.Create(new SmtpOptions
        {
            Host = _mailpit.Hostname,
            Port = _mailpit.GetMappedPublicPort(SmtpPort),
            SecureSocketOptions = secureSocketOptions,
            FromAddress = "no-reply@perfume-review.local",
            FromName = "Perfume Review",
        }));

    // 宛先が to のメールを、Mailpit から探して中身（JSON）を返す。無ければ null。
    // テストごとに宛先を変えるので、ほかのテストのメールとは混ざらない
    private async Task<JsonElement?> FindMessageAsync(string to)
    {
        // 一覧には件名などの要約だけが入っているので、ID を見つけてから中身を取り直す
        var list = await _mailpitApi.GetFromJsonAsync<JsonElement>("api/v1/messages");
        foreach (var summary in list.GetProperty("messages").EnumerateArray())
        {
            var recipients = summary.GetProperty("To").EnumerateArray()
                .Select(recipient => recipient.GetProperty("Address").GetString());
            if (recipients.Contains(to))
            {
                var id = summary.GetProperty("ID").GetString();
                return await _mailpitApi.GetFromJsonAsync<JsonElement>($"api/v1/message/{id}");
            }
        }
        return null;
    }

    [Fact]
    public async Task 送ったメールが宛先と件名と本文と送信元のとおりに届く()
    {
        // Arrange：件名と本文は日本語にして、文字化けしないことも確かめる
        var to = $"to-{Guid.NewGuid():N}@example.com";
        var message = new EmailMessage(to, "確認コードのお知らせ", "確認コードは 123456 です。");
        var sender = CreateSender();

        // Act
        await sender.SendAsync(message);

        // Assert
        var received = await FindMessageAsync(to);
        Assert.NotNull(received);
        var mail = received.Value;
        Assert.Equal("確認コードのお知らせ", mail.GetProperty("Subject").GetString());
        // 本文の末尾に改行が付いて届くことがあるので、末尾の空白は比べない
        Assert.Equal("確認コードは 123456 です。", mail.GetProperty("Text").GetString()?.TrimEnd());
        Assert.Equal("no-reply@perfume-review.local", mail.GetProperty("From").GetProperty("Address").GetString());
        Assert.Equal("Perfume Review", mail.GetProperty("From").GetProperty("Name").GetString());
        // HTML の本文は作らない（テキストだけ）
        Assert.Equal("", mail.GetProperty("HTML").GetString());
    }

    [Fact]
    public async Task StartTlsのままだと暗号化に対応しないサーバーには送らずに失敗する()
    {
        // Arrange：本番の既定と同じ StartTls にする。Mailpit は暗号化（STARTTLS）に対応していない
        var to = $"to-{Guid.NewGuid():N}@example.com";
        var message = new EmailMessage(to, "件名", "本文");
        var sender = CreateSender(SecureSocketOptions.StartTls);

        // Act & Assert：暗号化なしで続けずに、例外になる（MailKit の既定の Auto だと、ここで送れてしまう）
        await Assert.ThrowsAsync<NotSupportedException>(() => sender.SendAsync(message));

        // Assert：メールは届いていない
        Assert.Null(await FindMessageAsync(to));
    }
}
