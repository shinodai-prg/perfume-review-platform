using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PerfumeReview.Api.Data;
using PerfumeReview.Api.Domain;

namespace PerfumeReview.Api.IntegrationTests;

// 登録の1つ目（POST /api/auth/register）の統合テスト（ADR0008）。
// メールは CustomWebApplicationFactory で偽物（FakeEmailSender）に差し替えてある
public class RegisterApiTests : IClassFixture<CustomWebApplicationFactory>
{
    private const string RegisterUrl = "/api/auth/register";

    private readonly CustomWebApplicationFactory _factory;
    private readonly HttpClient _client;

    public RegisterApiTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    // 確認前の登録を、API を通さずに直接読む（大文字小文字の違いは同じとみなす）
    private async Task<List<PendingRegistration>> FindPendingAsync(string email)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.PendingRegistrations.AsNoTracking()
            .Where(p => p.Email.ToLower() == email.ToLower())
            .ToListAsync();
    }

    // そのメールアドレスのユーザーが DB に保存されているか
    private async Task<bool> UserExistsAsync(string email)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Users.AsNoTracking().AnyAsync(u => u.Email.ToLower() == email.ToLower());
    }

    [Fact]
    public async Task 未登録のメールアドレスなら202で本文なしを返し確認コードのメールを送る()
    {
        // Arrange
        var email = TestUsers.UniqueEmail();

        // Act
        var response = await _client.PostAsJsonAsync(RegisterUrl, new { email });

        // Assert：202 Accepted で、本文は空
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsStringAsync());

        // Assert：6桁のコードの入ったメールが1通届いている
        var messages = _factory.EmailSender.MessagesTo(email);
        Assert.Single(messages);
        Assert.Matches("^[0-9]{6}$", _factory.EmailSender.LatestCodeFor(email));

        // Assert：確認前の登録が1行でき、users にはまだいない（確認が済むまでログインできない）
        Assert.Single(await FindPendingAsync(email));
        Assert.False(await UserExistsAsync(email));
    }

    [Fact]
    public async Task 登録済みのメールアドレスでも202で本文なしを返しコードではなく登録済みの知らせを送る()
    {
        // Arrange：先に登録を済ませておく
        var email = TestUsers.UniqueEmail();
        await TestUsers.RegisterAsync(_factory, email);
        var before = _factory.EmailSender.MessagesTo(email).Count;

        // Act
        var response = await _client.PostAsJsonAsync(RegisterUrl, new { email });

        // Assert：未登録のときと同じ 202・本文なし（応答から登録済みかどうかが分からない）
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsStringAsync());

        // Assert：新しく届いたメールは1通で、確認コードは入っていない
        var added = _factory.EmailSender.MessagesTo(email).Skip(before).ToList();
        var message = Assert.Single(added);
        Assert.DoesNotMatch("[0-9]{6}", message.TextBody);
        Assert.Contains("すでに登録", message.TextBody);

        // Assert：確認前の登録は作らない
        Assert.Empty(await FindPendingAsync(email));
    }

    [Theory]
    [InlineData("{0}")]             // まったく同じ
    [InlineData("{1}@EXAMPLE.COM")] // ドメインだけ大文字
    [InlineData("{2}@example.com")] // @ より前だけ大文字
    public async Task 大文字小文字だけが違うメールアドレスも登録済みとみなす(string format)
    {
        // Arrange：「user-<GUID>@example.com」で登録を済ませておく
        var email = TestUsers.UniqueEmail();
        var local = email.Split('@')[0];
        await TestUsers.RegisterAsync(_factory, email);

        // Act
        var other = string.Format(format, email, local, local.ToUpperInvariant());
        var response = await _client.PostAsJsonAsync(RegisterUrl, new { email = other });

        // Assert：応答は同じ 202 で、確認前の登録は作らない
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Empty(await FindPendingAsync(email));
    }

    [Fact]
    public async Task 同じメールアドレスで登録し直すと1行のまま上書きされ試した回数が0に戻る()
    {
        // Arrange：1回目の登録をして、試した回数を直接2にしておく
        var email = TestUsers.UniqueEmail();
        await _client.PostAsJsonAsync(RegisterUrl, new { email });
        var first = Assert.Single(await FindPendingAsync(email));
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.PendingRegistrations.Where(p => p.Id == first.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.AttemptCount, 2));
        }

        // Act：大文字にしたアドレスで、もう一度登録する
        var response = await _client.PostAsJsonAsync(RegisterUrl, new { email = email.ToUpperInvariant() });

        // Assert：行は1つのまま（同じ行が上書きされた）で、コードのハッシュが変わり、回数は0に戻っている
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var second = Assert.Single(await FindPendingAsync(email));
        Assert.Equal(first.Id, second.Id);
        Assert.NotEqual(first.CodeHash, second.CodeHash);
        Assert.Equal(0, second.AttemptCount);

        // Assert：メールアドレスは、新しく入力されたままの形で保存される
        Assert.Equal(email.ToUpperInvariant(), second.Email);
    }

    [Fact]
    public async Task 同じメールアドレスで同時に登録しても確認前の登録は1行だけになる()
    {
        // Arrange：大文字小文字だけが違う、同じメールアドレスを5つ用意する
        var email = TestUsers.UniqueEmail();
        var emails = Enumerable.Range(0, 5).Select(i => i % 2 == 0 ? email : email.ToUpperInvariant());

        // Act：待たずに同時に送る
        var responses = await Task.WhenAll(emails.Select(e => _client.PostAsJsonAsync(RegisterUrl, new { email = e })));

        // Assert：どれも 202 で、DB の一意インデックスが1行にそろえている（使えるコードはいつも1つ）
        Assert.All(responses, r => Assert.Equal(HttpStatusCode.Accepted, r.StatusCode));
        Assert.Single(await FindPendingAsync(email));
    }

    [Fact]
    public async Task 確認コードは平文でもただのSHA256でもなく鍵付きのHMACで保存される()
    {
        // Arrange
        var email = TestUsers.UniqueEmail();

        // Act
        await _client.PostAsJsonAsync(RegisterUrl, new { email });
        var code = _factory.EmailSender.LatestCodeFor(email);
        var pending = Assert.Single(await FindPendingAsync(email));

        // Assert：平文でも、鍵なしの SHA-256 でもない
        var codeBytes = Encoding.UTF8.GetBytes(code);
        Assert.NotEqual(codeBytes, pending.CodeHash);
        Assert.NotEqual(SHA256.HashData(codeBytes), pending.CodeHash);

        // Assert：テスト用の鍵で作った HMAC-SHA256 と一致する（32バイト）
        var key = Encoding.UTF8.GetBytes(_factory.VerificationCodeHmacKey);
        Assert.Equal(HMACSHA256.HashData(key, codeBytes), pending.CodeHash);
        Assert.Equal(32, pending.CodeHash.Length);
    }

    [Theory]
    [InlineData("")]             // 空
    [InlineData("not-an-email")] // メールアドレスの形ではない
    public async Task メールアドレスの形が正しくないと400を返しメールを送らない(string email)
    {
        // Arrange
        var before = _factory.EmailSender.SentMessages.Count;

        // Act
        var response = await _client.PostAsJsonAsync(RegisterUrl, new { email });

        // Assert：入力チェックで弾かれる（登録済みかどうかとは関係なく決まるので、列挙には使えない）
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation_failed", await response.ReadErrorCodeAsync());
        Assert.Equal(before, _factory.EmailSender.SentMessages.Count);
    }
}
