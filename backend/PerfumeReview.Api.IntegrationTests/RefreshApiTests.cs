using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PerfumeReview.Api.Data;
using PerfumeReview.Api.Domain;
using PerfumeReview.Api.Dtos;

namespace PerfumeReview.Api.IntegrationTests;

// Refresh Token での更新（POST /api/auth/refresh）の統合テスト（ADR0006）。
// 有効期限や系列の上限は、時間を進める代わりに、DB の行を直接書き換えて確かめる
public class RefreshApiTests : IClassFixture<CustomWebApplicationFactory>
{
    private const string RefreshUrl = "/api/auth/refresh";

    private readonly CustomWebApplicationFactory _factory;
    private readonly HttpClient _client;

    public RefreshApiTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    // Refresh Token を送って更新する
    private Task<HttpResponseMessage> RefreshAsync(string refreshToken)
        => _client.PostAsJsonAsync(RefreshUrl, new { refreshToken });

    // DB に保存されるはずの値（トークンの文字列を UTF-8 でバイトにした SHA-256）
    private static byte[] Sha256(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));

    // トークンの行を DB から読む。見つからなければ null
    private async Task<RefreshToken?> FindRowAsync(string token)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hash = Sha256(token);
        return await db.RefreshTokens.AsNoTracking().FirstOrDefaultAsync(t => t.TokenHash == hash);
    }

    // トークンの行の有効期限を、DB で直接書き換える
    private async Task SetExpiresAsync(string token, DateTime expiresAt, DateTime familyExpiresAt)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hash = Sha256(token);
        await db.RefreshTokens
            .Where(t => t.TokenHash == hash)
            .ExecuteUpdateAsync(s => s
                .SetProperty(t => t.ExpiresAt, expiresAt)
                .SetProperty(t => t.FamilyExpiresAt, familyExpiresAt));
    }

    // 401で、エラーコードが invalid_refresh_token であることを確かめる
    private static async Task AssertInvalidRefreshTokenAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("invalid_refresh_token", await response.ReadErrorCodeAsync());
    }

    // ---- ① RefreshTokenGenerator（トークンの作り方と保存の形） ----

    [Fact]
    public async Task RefreshTokenは32バイトの乱数をBase64Urlにした43文字でログインのたびに違う()
    {
        // Act：同じユーザーで2回ログインする
        var email = TestUsers.UniqueEmail();
        await TestUsers.RegisterAsync(_factory, email);
        var first = await TestUsers.LoginForTokensAsync(_client, email);
        var second = await TestUsers.LoginForTokensAsync(_client, email);

        // Assert：32バイトを Base64Url（パディングなし）にすると43文字で、URL にそのまま載せられる文字だけになる
        Assert.Matches("^[A-Za-z0-9_-]{43}$", first.RefreshToken);
        Assert.NotEqual(first.RefreshToken, second.RefreshToken);
    }

    [Fact]
    public async Task DBにはRefreshTokenそのものではなくSHA256のハッシュだけを保存する()
    {
        // Arrange
        var login = await TestUsers.RegisterAndLoginAsync(_factory);

        // Act
        var row = await FindRowAsync(login.RefreshToken);

        // Assert：SHA-256 で探すと見つかり、保存されているのは32バイトのハッシュ
        Assert.NotNull(row);
        Assert.Equal(32, row.TokenHash.Length);
        Assert.NotEqual(Encoding.UTF8.GetBytes(login.RefreshToken), row.TokenHash);
    }

    [Fact]
    public async Task ログインすると新しい系列を始め有効期限は7日で系列の上限は30日になる()
    {
        // Arrange・Act
        var login = await TestUsers.RegisterAndLoginAsync(_factory);
        var row = await FindRowAsync(login.RefreshToken);

        // Assert
        Assert.NotNull(row);
        Assert.NotEqual(Guid.Empty, row.FamilyId);
        Assert.Null(row.RevokedAt);
        Assert.Equal(TimeSpan.FromDays(7), row.ExpiresAt - row.CreatedAt);
        Assert.Equal(TimeSpan.FromDays(30), row.FamilyExpiresAt - row.CreatedAt);
    }

    // ---- ② UserService.RefreshAsync（更新とローテーション） ----

    [Fact]
    public async Task RefreshTokenで更新すると200と新しいAccessTokenとRefreshTokenを返す()
    {
        // Arrange
        var login = await TestUsers.RegisterAndLoginAsync(_factory);

        // Act
        var response = await RefreshAsync(login.RefreshToken);

        // Assert：200で、新しい Refresh Token が返る（ローテーション）
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var refreshed = await response.Content.ReadFromJsonAsync<TokenResponse>();
        Assert.NotNull(refreshed);
        Assert.Equal("Bearer", refreshed.TokenType);
        Assert.Equal(900, refreshed.ExpiresIn);
        Assert.NotEqual(login.RefreshToken, refreshed.RefreshToken);

        // Assert：新しい Access Token で、保護された API を呼べる
        var me = new HttpRequestMessage(HttpMethod.Get, "/api/users/me");
        me.Headers.Authorization = new AuthenticationHeaderValue("Bearer", refreshed.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await _client.SendAsync(me)).StatusCode);
    }

    [Fact]
    public async Task 更新すると古い行は使えなくなり新しい行は系列のIDと系列の上限を引き継ぐ()
    {
        // Arrange
        var login = await TestUsers.RegisterAndLoginAsync(_factory);
        var before = await FindRowAsync(login.RefreshToken);

        // Act
        var response = await RefreshAsync(login.RefreshToken);
        var refreshed = await response.Content.ReadFromJsonAsync<TokenResponse>();

        // Assert：古い行は消さずに revoked_at が入る（使い回しの検知に使う）
        var used = await FindRowAsync(login.RefreshToken);
        Assert.NotNull(used);
        Assert.NotNull(used.RevokedAt);

        // Assert：新しい行は同じ系列で、系列の上限は延びず、有効期限は作った時から7日（スライディング）
        var next = await FindRowAsync(refreshed!.RefreshToken);
        Assert.NotNull(next);
        Assert.Null(next.RevokedAt);
        Assert.Equal(before!.UserId, next.UserId);
        Assert.Equal(before.FamilyId, next.FamilyId);
        Assert.Equal(before.FamilyExpiresAt, next.FamilyExpiresAt);
        Assert.Equal(TimeSpan.FromDays(7), next.ExpiresAt - next.CreatedAt);
    }

    [Fact]
    public async Task 新しいRefreshTokenで続けて更新できる()
    {
        // Arrange
        var login = await TestUsers.RegisterAndLoginAsync(_factory);
        var token = login.RefreshToken;

        // Act・Assert：受け取ったトークンに乗り換えながら、3回続けて更新できる
        for (var i = 0; i < 3; i++)
        {
            var response = await RefreshAsync(token);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            token = (await response.Content.ReadFromJsonAsync<TokenResponse>())!.RefreshToken;
        }
    }

    [Fact]
    public async Task 系列の上限が7日より近いときは新しいトークンの有効期限を系列の上限にそろえる()
    {
        // Arrange：系列の上限が残り1日の状態にする
        var login = await TestUsers.RegisterAndLoginAsync(_factory);
        var familyExpiresAt = DateTime.UtcNow.AddDays(1);
        await SetExpiresAsync(login.RefreshToken, expiresAt: familyExpiresAt, familyExpiresAt: familyExpiresAt);

        // Act
        var response = await RefreshAsync(login.RefreshToken);

        // Assert：更新はできるが、新しいトークンの有効期限は7日後ではなく系列の上限になる
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var refreshed = await response.Content.ReadFromJsonAsync<TokenResponse>();
        var next = await FindRowAsync(refreshed!.RefreshToken);
        Assert.NotNull(next);
        Assert.Equal(next.FamilyExpiresAt, next.ExpiresAt);
    }

    [Fact]
    public async Task 使用済みのRefreshTokenをもう一度送ると401を返す()
    {
        // Arrange：1回更新して、最初のトークンを使用済みにする
        var login = await TestUsers.RegisterAndLoginAsync(_factory);
        Assert.Equal(HttpStatusCode.OK, (await RefreshAsync(login.RefreshToken)).StatusCode);

        // Act
        var response = await RefreshAsync(login.RefreshToken);

        // Assert
        await AssertInvalidRefreshTokenAsync(response);
    }

    [Fact]
    public async Task 有効期限が切れたRefreshTokenは401を返す()
    {
        // Arrange：有効期限を1分前にする（系列の上限はまだ先）
        var login = await TestUsers.RegisterAndLoginAsync(_factory);
        var now = DateTime.UtcNow;
        await SetExpiresAsync(login.RefreshToken, expiresAt: now.AddMinutes(-1), familyExpiresAt: now.AddDays(20));

        // Act
        var response = await RefreshAsync(login.RefreshToken);

        // Assert
        await AssertInvalidRefreshTokenAsync(response);
    }

    [Fact]
    public async Task 発行していないRefreshTokenは401を返す()
    {
        // Act：形は正しいが、DB に無いトークン
        var unknown = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var response = await RefreshAsync(unknown);

        // Assert
        await AssertInvalidRefreshTokenAsync(response);
    }

    [Fact]
    public async Task 同じRefreshTokenで同時に更新すると成功は1回だけで受け取ったトークンも止まる()
    {
        // Arrange
        var login = await TestUsers.RegisterAndLoginAsync(_factory);

        // Act：同じトークンで5回同時に更新する
        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => RefreshAsync(login.RefreshToken)));

        // Assert：200は1回だけで、残りは401。系列に使える行が2つ以上できない
        var ok = Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        Assert.All(responses.Where(r => r.StatusCode != HttpStatusCode.OK),
            r => Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode));

        // Assert：遅れたリクエストは使い回しと同じ扱いなので、200で受け取ったトークンも止まる（ADR0006。猶予期間は設けない）。
        // 遅れたリクエストが「読んだ時点で使用済み」と「UPDATE の時点で使用済み」のどちらに入っても、系列は止まる
        var refreshed = await ok.Content.ReadFromJsonAsync<TokenResponse>();
        var row = await FindRowAsync(refreshed!.RefreshToken);
        Assert.NotNull(row);
        Assert.NotNull(row.RevokedAt);
    }

    [Fact]
    public async Task RefreshTokenが空なら400を返す()
    {
        // Act
        var response = await RefreshAsync("");

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation_failed", await response.ReadErrorCodeAsync());
    }

    // ---- ③ 使い回しの検知（使用済みのトークンが届いたら系列を止める） ----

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
    public async Task 使用済みのRefreshTokenが届いたら同じ系列のまだ使えるトークンも使えなくなる()
    {
        // Arrange：攻撃者が先に更新して Current を受け取り、正しいユーザーの手元には Used が残っている、という状況
        var (used, current) = await RotateOnceAsync();

        // Act：使用済みのトークンが届く（使い回しの検知）
        await AssertInvalidRefreshTokenAsync(await RefreshAsync(used));

        // Assert：まだ使えたはずの Current も止まっている
        var currentRow = await FindRowAsync(current);
        Assert.NotNull(currentRow);
        Assert.NotNull(currentRow.RevokedAt);
        await AssertInvalidRefreshTokenAsync(await RefreshAsync(current));
    }

    [Fact]
    public async Task 使用済みのRefreshTokenは期限が切れていても系列を止める()
    {
        // Arrange：使用済みのトークンの有効期限を1分前にする（系列の上限はまだ先）
        var (used, current) = await RotateOnceAsync();
        var now = DateTime.UtcNow;
        await SetExpiresAsync(used, expiresAt: now.AddMinutes(-1), familyExpiresAt: now.AddDays(20));

        // Act
        await AssertInvalidRefreshTokenAsync(await RefreshAsync(used));

        // Assert：期限切れより使用済みを先に判定するので、系列が止まる
        await AssertInvalidRefreshTokenAsync(await RefreshAsync(current));
    }

    [Fact]
    public async Task 使い回しを検知しても別の系列は止めない()
    {
        // Arrange：同じユーザーが2回ログインする（PC とスマホ、のように系列が2つできる）
        var email = TestUsers.UniqueEmail();
        await TestUsers.RegisterAsync(_factory, email);
        var pc = await TestUsers.LoginForTokensAsync(_client, email);
        var phone = await TestUsers.LoginForTokensAsync(_client, email);

        // PC の系列で1回更新して、最初のトークンを使用済みにする
        Assert.Equal(HttpStatusCode.OK, (await RefreshAsync(pc.RefreshToken)).StatusCode);

        // Act：PC の系列で使い回しを検知させる
        await AssertInvalidRefreshTokenAsync(await RefreshAsync(pc.RefreshToken));

        // Assert：スマホの系列はそのまま更新できる
        Assert.Equal(HttpStatusCode.OK, (await RefreshAsync(phone.RefreshToken)).StatusCode);
    }

    [Fact]
    public async Task 系列を止めてもすでに使えなくなっていた行のrevoked_atは書き換えない()
    {
        // Arrange
        var (used, _) = await RotateOnceAsync();
        var before = await FindRowAsync(used);

        // Act
        await AssertInvalidRefreshTokenAsync(await RefreshAsync(used));

        // Assert：使用済みの行の revoked_at は、ローテーションで使われた時刻のまま
        var after = await FindRowAsync(used);
        Assert.Equal(before!.RevokedAt, after!.RevokedAt);
    }
}
