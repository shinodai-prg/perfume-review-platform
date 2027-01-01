using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using PerfumeReview.Api.Dtos;

namespace PerfumeReview.Api.IntegrationTests;

// 保護された API（GET /api/users/me）の統合テスト。
// 正しくないトークン（無い・改ざん・別の鍵・発行元や宛先の違い・期限切れ・署名なし）を、すべて401で弾くかを確かめる
public class UsersMeApiTests : IClassFixture<CustomWebApplicationFactory>
{
    private const string MeUrl = "/api/users/me";

    private readonly CustomWebApplicationFactory _factory;
    private readonly HttpClient _client;

    public UsersMeApiTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    // Authorization: Bearer <token> を付けて GET する
    private Task<HttpResponseMessage> GetMeAsync(string? token)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, MeUrl);
        if (token != null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }
        return _client.SendAsync(request);
    }

    // 401で、Problem Details の本文にエラーコード unauthorized が入っていることを確かめる
    private static async Task AssertUnauthorizedAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("unauthorized", await response.ReadErrorCodeAsync());
    }

    [Fact]
    public async Task ログインで受け取ったトークンを付けると200と本人の情報を返す()
    {
        // Arrange
        var email = TestUsers.UniqueEmail();
        var user = await TestUsers.RegisterAsync(_factory, email, "金木犀");
        var token = await TestUsers.LoginAsync(_client, email);

        // Act
        var response = await GetMeAsync(token);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var me = await response.Content.ReadFromJsonAsync<UserResponse>();
        Assert.Equal(user, me);
    }

    [Fact]
    public async Task テストで作った正しいトークンも受け付けられる()
    {
        // 下の「正しくないトークン」のテストが、作り方の誤りではなく検証で弾かれていることを確かめるための対照
        var user = await TestUsers.RegisterAsync(_factory, TestUsers.UniqueEmail());

        var response = await GetMeAsync(TestTokens.Create(user.Id, _factory.JwtSigningKey));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task トークンが無いと401を返す()
    {
        await AssertUnauthorizedAsync(await GetMeAsync(null));
    }

    [Fact]
    public async Task ペイロードを書き換えたトークンは401を返す()
    {
        // Arrange：2人登録し、1人目のトークンの sub を2人目のIDに書き換える（署名はそのまま）
        var first = TestUsers.UniqueEmail();
        await TestUsers.RegisterAsync(_factory, first);
        var second = await TestUsers.RegisterAsync(_factory, TestUsers.UniqueEmail());
        var token = await TestUsers.LoginAsync(_client, first);

        // Act：他人になりすまそうとする
        var response = await GetMeAsync(TestTokens.ReplaceSubject(token, second.Id));

        // Assert：署名が合わないので弾かれる
        await AssertUnauthorizedAsync(response);
    }

    [Fact]
    public async Task 別の鍵で署名したトークンは401を返す()
    {
        var user = await TestUsers.RegisterAsync(_factory, TestUsers.UniqueEmail());
        var otherKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));

        await AssertUnauthorizedAsync(await GetMeAsync(TestTokens.Create(user.Id, otherKey)));
    }

    [Fact]
    public async Task 発行元が違うトークンは401を返す()
    {
        var user = await TestUsers.RegisterAsync(_factory, TestUsers.UniqueEmail());

        await AssertUnauthorizedAsync(await GetMeAsync(
            TestTokens.Create(user.Id, _factory.JwtSigningKey, issuer: "other-issuer")));
    }

    [Fact]
    public async Task 宛先が違うトークンは401を返す()
    {
        var user = await TestUsers.RegisterAsync(_factory, TestUsers.UniqueEmail());

        await AssertUnauthorizedAsync(await GetMeAsync(
            TestTokens.Create(user.Id, _factory.JwtSigningKey, audience: "other-api")));
    }

    [Fact]
    public async Task 有効期限が切れたトークンは401を返す()
    {
        // Arrange：25分前に発行し、10分前に期限が切れたトークン
        var user = await TestUsers.RegisterAsync(_factory, TestUsers.UniqueEmail());
        var now = DateTime.UtcNow;
        var token = TestTokens.Create(user.Id, _factory.JwtSigningKey,
            issuedAt: now.AddMinutes(-25), expires: now.AddMinutes(-10));

        // Act & Assert
        await AssertUnauthorizedAsync(await GetMeAsync(token));
    }

    [Fact]
    public async Task 署名の無いトークンは401を返す()
    {
        // alg: none の、署名が空のトークン。署名を確かめない設定だと、誰でも好きな sub で通ってしまう
        var user = await TestUsers.RegisterAsync(_factory, TestUsers.UniqueEmail());

        await AssertUnauthorizedAsync(await GetMeAsync(TestTokens.Create(user.Id, signingKey: null)));
    }

    [Fact]
    public async Task 正しいトークンでもユーザーが存在しなければ404を返す()
    {
        // テストでは long の最大値の ID のユーザーは作らない
        var response = await GetMeAsync(TestTokens.Create(long.MaxValue, _factory.JwtSigningKey));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("user_not_found", await response.ReadErrorCodeAsync());
    }
}
