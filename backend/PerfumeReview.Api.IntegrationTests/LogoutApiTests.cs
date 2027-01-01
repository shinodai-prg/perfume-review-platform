using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using PerfumeReview.Api.Dtos;

namespace PerfumeReview.Api.IntegrationTests;

// ログアウト（POST /api/auth/logout）の統合テスト（ADR0006）。
// どれも Access Token を付けずに呼ぶ（Refresh Token だけで本人を確かめる）
public class LogoutApiTests : IClassFixture<CustomWebApplicationFactory>
{
    private const string LogoutUrl = "/api/auth/logout";
    private const string RefreshUrl = "/api/auth/refresh";

    private readonly CustomWebApplicationFactory _factory;
    private readonly HttpClient _client;

    public LogoutApiTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    // Refresh Token を送ってログアウトする
    private Task<HttpResponseMessage> LogoutAsync(string refreshToken)
        => _client.PostAsJsonAsync(LogoutUrl, new { refreshToken });

    // Refresh Token を送って更新する
    private Task<HttpResponseMessage> RefreshAsync(string refreshToken)
        => _client.PostAsJsonAsync(RefreshUrl, new { refreshToken });

    // 1回更新して、使用済みになった最初のトークンと、受け取った新しいトークンを返す
    private async Task<(string Used, string Current)> RotateOnceAsync()
    {
        var login = await TestUsers.RegisterAndLoginAsync(_factory);
        var response = await RefreshAsync(login.RefreshToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var refreshed = await response.Content.ReadFromJsonAsync<TokenResponse>();
        return (login.RefreshToken, refreshed!.RefreshToken);
    }

    [Fact]
    public async Task ログアウトすると204を返しそのRefreshTokenでは更新できなくなる()
    {
        // Arrange
        var login = await TestUsers.RegisterAndLoginAsync(_factory);

        // Act
        var response = await LogoutAsync(login.RefreshToken);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(login.RefreshToken)).StatusCode);
    }

    [Fact]
    public async Task 使用済みのRefreshTokenでログアウトしても系列を止めて204を返す()
    {
        // Arrange
        var (used, current) = await RotateOnceAsync();

        // Act：手元に古いトークンしか残っていなくても、ログアウトできる
        var response = await LogoutAsync(used);

        // Assert：同じ系列の、まだ使えたトークンも止まる
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(current)).StatusCode);
    }

    [Fact]
    public async Task ログアウトしても別の系列は止めない()
    {
        // Arrange：同じユーザーが PC とスマホでログインしている
        var email = TestUsers.UniqueEmail();
        await TestUsers.RegisterAsync(_factory, email);
        var pc = await TestUsers.LoginForTokensAsync(_client, email);
        var phone = await TestUsers.LoginForTokensAsync(_client, email);

        // Act：PC だけログアウトする
        Assert.Equal(HttpStatusCode.NoContent, (await LogoutAsync(pc.RefreshToken)).StatusCode);

        // Assert：スマホはそのまま更新できる
        Assert.Equal(HttpStatusCode.OK, (await RefreshAsync(phone.RefreshToken)).StatusCode);
    }

    [Fact]
    public async Task 同じRefreshTokenで2回ログアウトしても204を返す()
    {
        // Arrange
        var login = await TestUsers.RegisterAndLoginAsync(_factory);
        Assert.Equal(HttpStatusCode.NoContent, (await LogoutAsync(login.RefreshToken)).StatusCode);

        // Act
        var response = await LogoutAsync(login.RefreshToken);

        // Assert：何回呼んでも結果が同じ
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task 発行していないRefreshTokenでも204を返す()
    {
        // Act：形は正しいが、DB に無いトークン
        var unknown = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var response = await LogoutAsync(unknown);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task ログアウトしてもAccessTokenは有効期限まで使える()
    {
        // Arrange
        var login = await TestUsers.RegisterAndLoginAsync(_factory);

        // Act
        Assert.Equal(HttpStatusCode.NoContent, (await LogoutAsync(login.RefreshToken)).StatusCode);

        // Assert：Access Token は DB を見ずに確かめるので、止まらない（ADR0006 で受け入れたトレードオフ）
        var me = new HttpRequestMessage(HttpMethod.Get, "/api/users/me");
        me.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await _client.SendAsync(me)).StatusCode);
    }

    [Fact]
    public async Task RefreshTokenが空なら400を返す()
    {
        // Act
        var response = await LogoutAsync("");

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation_failed", await response.ReadErrorCodeAsync());
    }
}
