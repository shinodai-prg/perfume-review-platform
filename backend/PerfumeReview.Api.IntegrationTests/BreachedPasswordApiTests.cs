using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PerfumeReview.Api.Data;

namespace PerfumeReview.Api.IntegrationTests;

// 登録 API で、漏えい済みパスワードと照合することの統合テスト（ADR0007）。
// HIBP は CustomWebApplicationFactory で偽物（FakeBreachedPasswordChecker）に差し替えてある
public class BreachedPasswordApiTests : IClassFixture<CustomWebApplicationFactory>
{
    private const string RegisterUrl = "/api/auth/register";

    private readonly CustomWebApplicationFactory _factory;
    private readonly HttpClient _client;

    public BreachedPasswordApiTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private static string UniqueEmail() => $"user-{Guid.NewGuid():N}@example.com";

    // 照合が呼ばれたかを確かめるときに、ほかのテストのパスワードと混ざらないように、毎回違うパスワードを作る
    private static string UniquePassword() => $"kinmokusei-{Guid.NewGuid():N}";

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
        var email = UniqueEmail();

        // Act
        var response = await _client.PostAsJsonAsync(RegisterUrl,
            new { email, password = FakeBreachedPasswordChecker.BreachedPassword, displayName = "金木犀" });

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
    public async Task 漏えい済みでないパスワードは照合したうえで登録できる()
    {
        // Arrange
        var email = UniqueEmail();
        var password = UniquePassword();

        // Act
        var response = await _client.PostAsJsonAsync(RegisterUrl,
            new { email, password, displayName = "金木犀" });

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
        var email = UniqueEmail();

        // Act：偽物が Unavailable を返すパスワードで登録する
        var response = await _client.PostAsJsonAsync(RegisterUrl,
            new { email, password = FakeBreachedPasswordChecker.UnavailablePassword, displayName = "金木犀" });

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
        var response = await _client.PostAsJsonAsync(RegisterUrl,
            new { email = UniqueEmail(), password, displayName = "金木犀" });

        // Assert：形の誤りは、照合より先にデータ注釈で止まる
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation_failed", await response.ReadErrorCodeAsync());

        // Assert：形が正しくないパスワードは、外部へ問い合わせない
        Assert.DoesNotContain(password, _factory.BreachedPasswordChecker.CheckedPasswords);
    }
}
