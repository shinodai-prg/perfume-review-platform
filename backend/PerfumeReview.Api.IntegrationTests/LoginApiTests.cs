using System.Net;
using System.Net.Http.Json;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using PerfumeReview.Api.Dtos;

namespace PerfumeReview.Api.IntegrationTests;

// ログイン API の統合テスト。このクラスのテストは、PostgreSQL のコンテナを1つ共有する
public class LoginApiTests : IClassFixture<CustomWebApplicationFactory>
{
    private const string LoginUrl = "/api/auth/login";

    private readonly CustomWebApplicationFactory _factory;
    private readonly HttpClient _client;

    public LoginApiTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task 登録したメールアドレスとパスワードでログインすると200とAccessTokenとRefreshTokenを返す()
    {
        // Arrange
        var email = TestUsers.UniqueEmail();
        await TestUsers.RegisterAsync(_factory, email);

        // Act
        var response = await _client.PostAsJsonAsync(LoginUrl, new { email, password = TestUsers.Password });

        // Assert：200で、Bearer のトークンと、有効期限までの秒数（15分 = 900秒）が返る
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var login = await response.Content.ReadFromJsonAsync<TokenResponse>();
        Assert.NotNull(login);
        Assert.False(string.IsNullOrEmpty(login.AccessToken));
        Assert.Equal("Bearer", login.TokenType);
        Assert.Equal(900, login.ExpiresIn);
        Assert.False(string.IsNullOrEmpty(login.RefreshToken));
    }

    [Fact]
    public async Task AccessTokenはHS256で署名され決めた6つのクレームだけを持つ()
    {
        // Arrange
        var email = TestUsers.UniqueEmail();
        var user = await TestUsers.RegisterAsync(_factory, email);

        // Act
        var token = await TestUsers.LoginAsync(_client, email);

        // JWT のヘッダーとペイロードは暗号化されていないので、鍵が無くても読める
        var jwt = new JsonWebToken(token);

        // Assert：ヘッダーの alg が HS256
        Assert.Equal(SecurityAlgorithms.HmacSha256, jwt.Alg);

        // Assert：sub・iss・aud が決めた値
        Assert.Equal(user.Id.ToString(), jwt.Subject);
        Assert.Equal(TestTokens.Issuer, jwt.Issuer);
        Assert.Equal([TestTokens.Audience], jwt.Audiences);

        // Assert：有効期限は発行から15分で、発行した時刻から使える（nbf = iat）
        Assert.Equal(TimeSpan.FromMinutes(15), jwt.ValidTo - jwt.IssuedAt);
        Assert.Equal(jwt.IssuedAt, jwt.ValidFrom);

        // Assert：クレームは sub・exp・iat・nbf・iss・aud の6つだけ（メールアドレスや表示名を入れていない）
        var names = jwt.Claims.Select(c => c.Type).Order().ToArray();
        Assert.Equal(["aud", "exp", "iat", "iss", "nbf", "sub"], names);
        Assert.DoesNotContain(email, token);
    }

    [Fact]
    public async Task メールアドレスの大文字小文字が違ってもログインできる()
    {
        // Arrange
        var email = TestUsers.UniqueEmail();
        await TestUsers.RegisterAsync(_factory, email);

        // Act
        var response = await _client.PostAsJsonAsync(LoginUrl, new { email = email.ToUpperInvariant(), password = TestUsers.Password });

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task パスワードが違うときと未登録のメールアドレスのときは同じ401を返す()
    {
        // Arrange
        var email = TestUsers.UniqueEmail();
        await TestUsers.RegisterAsync(_factory, email);

        // Act：パスワードだけが違う場合と、メールアドレスが登録されていない場合
        var wrongPassword = await _client.PostAsJsonAsync(LoginUrl, new { email, password = TestUsers.Password + "x" });
        var unknownEmail = await _client.PostAsJsonAsync(LoginUrl, new { email = TestUsers.UniqueEmail(), password = TestUsers.Password });

        // Assert：どちらも401で、エラーコードが invalid_credentials
        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknownEmail.StatusCode);
        Assert.Equal("invalid_credentials", await wrongPassword.ReadErrorCodeAsync());
        Assert.Equal("invalid_credentials", await unknownEmail.ReadErrorCodeAsync());

        // Assert：本文の説明（detail）も同じで、どちらが違ったかが分からない
        Assert.Equal(await wrongPassword.ReadDetailAsync(), await unknownEmail.ReadDetailAsync());
    }

    [Theory]
    [InlineData("", TestUsers.Password)]          // メールアドレスが空
    [InlineData("user@example.com", "")]          // パスワードが空
    public async Task 入力が足りないログインは400を返す(string email, string password)
    {
        // Act
        var response = await _client.PostAsJsonAsync(LoginUrl, new { email, password });

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation_failed", await response.ReadErrorCodeAsync());
    }
}
