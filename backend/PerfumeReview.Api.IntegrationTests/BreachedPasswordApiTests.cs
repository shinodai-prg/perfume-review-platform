using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PerfumeReview.Api.Data;

namespace PerfumeReview.Api.IntegrationTests;

// 登録で、漏えい済みパスワードと照合することの統合テスト（ADR0007）。
// パスワードは登録の2つ目（verify-email）で受け取るので、照合もそこで行う（ADR0008）。
// HIBP は CustomWebApplicationFactory で偽物（FakeBreachedPasswordChecker）に差し替えてある
public class BreachedPasswordApiTests : IClassFixture<CustomWebApplicationFactory>
{
    private const string RegisterUrl = "/api/auth/register";
    private const string VerifyUrl = "/api/auth/verify-email";

    private readonly CustomWebApplicationFactory _factory;
    private readonly HttpClient _client;

    public BreachedPasswordApiTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    // 照合が呼ばれたかを確かめるときに、ほかのテストのパスワードと混ざらないように、毎回違うパスワードを作る
    private static string UniquePassword() => $"kinmokusei-{Guid.NewGuid():N}";

    // 登録の1つ目を送り、届いたコードを返す
    private async Task<string> StartRegistrationAsync(string email)
    {
        var response = await _client.PostAsJsonAsync(RegisterUrl, new { email });
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        return _factory.EmailSender.LatestCodeFor(email);
    }

    private Task<HttpResponseMessage> VerifyAsync(string email, string code, string password)
        => _client.PostAsJsonAsync(VerifyUrl, new { email, code, password, displayName = "金木犀" });

    // そのメールアドレスのユーザーが DB に保存されているか（API を通さずに直接数える）
    private async Task<bool> UserExistsAsync(string email)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Users.AsNoTracking().AnyAsync(u => u.Email == email);
    }

    [Fact]
    public async Task 漏えい済みのパスワードで登録すると400とpassword_breachedを返し保存しない()
    {
        // Arrange
        var email = TestUsers.UniqueEmail();
        var code = await StartRegistrationAsync(email);

        // Act
        var response = await VerifyAsync(email, code, FakeBreachedPasswordChecker.BreachedPassword);

        // Assert：ステータスコードが400で、エラーコードが password_breached（形の誤りの validation_failed ではない）
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("password_breached", await response.ReadErrorCodeAsync());

        // Assert：断った理由を人が読める説明で伝えている（NIST の求め。言い回しは変わりうるので、中身は確かめない）
        Assert.False(string.IsNullOrWhiteSpace(await response.ReadDetailAsync()));

        // Assert：ユーザーは保存されていない
        Assert.False(await UserExistsAsync(email));
    }

    [Fact]
    public async Task 漏えい済みで断られたあと同じコードで別のパスワードを選べば登録できる()
    {
        // Arrange：漏えい済みのパスワードで一度断られる
        var email = TestUsers.UniqueEmail();
        var code = await StartRegistrationAsync(email);
        await VerifyAsync(email, code, FakeBreachedPasswordChecker.BreachedPassword);

        // Act：同じコードのまま、パスワードだけ選び直す
        var response = await VerifyAsync(email, code, UniquePassword());

        // Assert：コードを確かめる前に照合しているので、コードは試していない扱いのまま使える
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task 漏えい済みでないパスワードは照合したうえで登録できる()
    {
        // Arrange
        var email = TestUsers.UniqueEmail();
        var code = await StartRegistrationAsync(email);
        var password = UniquePassword();

        // Act
        var response = await VerifyAsync(email, code, password);

        // Assert：登録できた
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.True(await UserExistsAsync(email));

        // Assert：照合を飛ばしたのではなく、照合したうえで通っている
        Assert.Contains(password, _factory.BreachedPasswordChecker.CheckedPasswords);
    }

    [Fact]
    public async Task HIBPが応答しないときは照合を飛ばして登録を通す()
    {
        // Arrange
        var email = TestUsers.UniqueEmail();
        var code = await StartRegistrationAsync(email);

        // Act：偽物が Unavailable を返すパスワードで登録する
        var response = await VerifyAsync(email, code, FakeBreachedPasswordChecker.UnavailablePassword);

        // Assert：fail-open なので、登録を止めない（503 にしない。ADR0007）
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.True(await UserExistsAsync(email));
    }

    [Fact]
    public async Task 長さが足りないパスワードは照合せずに400のvalidation_failedを返す()
    {
        // Arrange：14文字（下限の15文字に1文字足りない）
        var password = "kinmokusei-14c";

        // Act
        var response = await VerifyAsync(TestUsers.UniqueEmail(), "123456", password);

        // Assert：形の誤りは、照合より先にデータ注釈で止まる
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation_failed", await response.ReadErrorCodeAsync());

        // Assert：形が正しくないパスワードは、外部へ問い合わせない
        Assert.DoesNotContain(password, _factory.BreachedPasswordChecker.CheckedPasswords);
    }

    [Fact]
    public async Task 登録の1つ目ではパスワードを受け取らないので照合しない()
    {
        // Arrange
        var before = _factory.BreachedPasswordChecker.CheckedPasswords.Count;

        // Act
        await StartRegistrationAsync(TestUsers.UniqueEmail());

        // Assert
        Assert.Equal(before, _factory.BreachedPasswordChecker.CheckedPasswords.Count);
    }
}
