using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PerfumeReview.Api.Data;
using PerfumeReview.Api.Domain;
using PerfumeReview.Api.Dtos;

namespace PerfumeReview.Api.IntegrationTests;

// 登録の2つ目（POST /api/auth/verify-email）の統合テスト（ADR0008）
public class VerifyEmailApiTests : IClassFixture<CustomWebApplicationFactory>
{
    private const string RegisterUrl = "/api/auth/register";
    private const string VerifyUrl = "/api/auth/verify-email";

    private readonly CustomWebApplicationFactory _factory;
    private readonly HttpClient _client;

    public VerifyEmailApiTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    // 登録の1つ目を送り、届いたコードを返す
    private async Task<string> StartRegistrationAsync(string email)
    {
        var response = await _client.PostAsJsonAsync(RegisterUrl, new { email });
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        return _factory.EmailSender.LatestCodeFor(email);
    }

    // 登録の2つ目を送る
    private Task<HttpResponseMessage> VerifyAsync(
        string email, string code, string password = TestUsers.Password, string displayName = "金木犀")
        => _client.PostAsJsonAsync(VerifyUrl, new { email, code, password, displayName });

    // 正しいコードとは違う6桁のコードを作る
    private static string WrongCode(string code) => ((int.Parse(code) + 1) % 1_000_000).ToString("D6");

    // DB を直接読み書きするためのスコープ
    private (IServiceScope Scope, AppDbContext Db) OpenDb()
    {
        var scope = _factory.Services.CreateScope();
        return (scope, scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private async Task<PendingRegistration?> FindPendingAsync(string email)
    {
        var (scope, db) = OpenDb();
        using (scope)
        {
            return await db.PendingRegistrations.AsNoTracking()
                .SingleOrDefaultAsync(p => p.Email.ToLower() == email.ToLower());
        }
    }

    private async Task<User?> FindUserAsync(string email)
    {
        var (scope, db) = OpenDb();
        using (scope)
        {
            return await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Email.ToLower() == email.ToLower());
        }
    }

    // 400 の invalid_verification_code で、ユーザーが作られていないことを確かめる
    private async Task AssertInvalidCodeAsync(HttpResponseMessage response, string email)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("invalid_verification_code", await response.ReadErrorCodeAsync());
        Assert.Null(await FindUserAsync(email));
    }

    [Fact]
    public async Task 正しいコードなら201でトークンを返しそのトークンで本人の情報を取れる()
    {
        // Arrange
        var email = TestUsers.UniqueEmail();
        var code = await StartRegistrationAsync(email);

        // Act
        var response = await VerifyAsync(email, code, displayName: "金木犀");

        // Assert：201 Created で、Access Token と Refresh Token が返る
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var tokens = await response.Content.ReadFromJsonAsync<TokenResponse>();
        Assert.NotNull(tokens);
        Assert.False(string.IsNullOrEmpty(tokens.AccessToken));
        Assert.False(string.IsNullOrEmpty(tokens.RefreshToken));
        Assert.Equal("Bearer", tokens.TokenType);

        // Assert：その Access Token で、登録した本人の情報を取れる（もう一度ログインしなくてよい）
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/users/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
        var me = await (await _client.SendAsync(request)).Content.ReadFromJsonAsync<UserResponse>();
        Assert.Equal(email, me!.Email);
        Assert.Equal("金木犀", me.DisplayName);

        // Assert：確認前の登録は消えている
        Assert.Null(await FindPendingAsync(email));
    }

    [Fact]
    public async Task 登録を済ませたあとは決めたパスワードでログインでき本文にパスワードを含めない()
    {
        // Arrange
        var email = TestUsers.UniqueEmail();
        var code = await StartRegistrationAsync(email);

        // Act
        var response = await VerifyAsync(email, code);
        var login = await _client.PostAsJsonAsync("/api/auth/login", new { email, password = TestUsers.Password });

        // Assert：本文にパスワードが含まれていない
        Assert.DoesNotContain(TestUsers.Password, await response.Content.ReadAsStringAsync());

        // Assert：ログインできる
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    [Fact]
    public async Task パスワードは平文ではなくハッシュで保存され元のパスワードで検証できる()
    {
        // Arrange
        var email = TestUsers.UniqueEmail();
        var code = await StartRegistrationAsync(email);

        // Act
        Assert.Equal(HttpStatusCode.Created, (await VerifyAsync(email, code)).StatusCode);
        var user = await FindUserAsync(email);

        // Assert：平文のまま保存されていない
        Assert.NotNull(user);
        Assert.DoesNotContain(TestUsers.Password, user.PasswordHash);

        // Assert：保存されたハッシュは、元のパスワードで検証が通り、違うパスワードでは通らない
        using var scope = _factory.Services.CreateScope();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();
        Assert.Equal(PasswordVerificationResult.Success,
            hasher.VerifyHashedPassword(user, user.PasswordHash, TestUsers.Password));
        Assert.Equal(PasswordVerificationResult.Failed,
            hasher.VerifyHashedPassword(user, user.PasswordHash, TestUsers.Password + "x"));
    }

    [Fact]
    public async Task メールアドレスは登録の1つ目で入力した形で保存され大文字小文字が違っても確認できる()
    {
        // Arrange：小文字で登録を始める
        var email = TestUsers.UniqueEmail();
        var code = await StartRegistrationAsync(email);

        // Act：大文字のアドレスで確認する
        var response = await VerifyAsync(email.ToUpperInvariant(), code);

        // Assert：確認でき、users には1つ目で入力した形（コードを受け取ったアドレス）で保存される
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(email, (await FindUserAsync(email))!.Email);
    }

    [Fact]
    public async Task コードが違うと400を返し試した回数が1増える()
    {
        // Arrange
        var email = TestUsers.UniqueEmail();
        var code = await StartRegistrationAsync(email);

        // Act
        var response = await VerifyAsync(email, WrongCode(code));

        // Assert
        await AssertInvalidCodeAsync(response, email);
        Assert.Equal(1, (await FindPendingAsync(email))!.AttemptCount);
    }

    [Fact]
    public async Task 四回間違えても五回目に正しいコードなら登録できる()
    {
        // Arrange
        var email = TestUsers.UniqueEmail();
        var code = await StartRegistrationAsync(email);

        // Act
        for (var i = 0; i < 4; i++)
        {
            await AssertInvalidCodeAsync(await VerifyAsync(email, WrongCode(code)), email);
        }
        var response = await VerifyAsync(email, code);

        // Assert
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task 五回間違えたら正しいコードでも登録できない()
    {
        // Arrange
        var email = TestUsers.UniqueEmail();
        var code = await StartRegistrationAsync(email);

        // Act
        for (var i = 0; i < 5; i++)
        {
            await AssertInvalidCodeAsync(await VerifyAsync(email, WrongCode(code)), email);
        }
        var response = await VerifyAsync(email, code);

        // Assert：上限に達したコードは、正しくても使えない。回数も上限のまま増えない
        await AssertInvalidCodeAsync(response, email);
        Assert.Equal(5, (await FindPendingAsync(email))!.AttemptCount);
    }

    [Fact]
    public async Task 同時にたくさん間違えても試せるのは五回までで正しいコードは通らない()
    {
        // Arrange
        var email = TestUsers.UniqueEmail();
        var code = await StartRegistrationAsync(email);

        // Act：違うコードを20件、待たずに同時に送る。そのあとで正しいコードを送る
        var wrong = Enumerable.Range(1, 20).Select(i => ((int.Parse(code) + i) % 1_000_000).ToString("D6"));
        await Task.WhenAll(wrong.Select(c => VerifyAsync(email, c)));
        var response = await VerifyAsync(email, code);

        // Assert：「読んでから比べて増やす」だと、全部が「まだ上限未満」と読んで上限を超えて試せてしまう。
        // 1本の UPDATE で数えているので、試した回数はちょうど5で止まり、正しいコードももう通らない
        Assert.Equal(5, (await FindPendingAsync(email))!.AttemptCount);
        await AssertInvalidCodeAsync(response, email);
    }

    [Fact]
    public async Task 登録し直すと古いコードは使えず新しいコードは使える()
    {
        // Arrange：2回登録して、2通のコードを受け取る
        var email = TestUsers.UniqueEmail();
        var oldCode = await StartRegistrationAsync(email);
        var newCode = await StartRegistrationAsync(email);

        // 乱数でたまたま同じコードになったときは、古いコードの確認ができないので飛ばす（100万分の1）
        if (oldCode == newCode)
        {
            return;
        }

        // Act / Assert：古いコードは使えない
        await AssertInvalidCodeAsync(await VerifyAsync(email, oldCode), email);

        // Act / Assert：新しいコードは使える
        Assert.Equal(HttpStatusCode.Created, (await VerifyAsync(email, newCode)).StatusCode);
    }

    [Fact]
    public async Task 期限が切れたコードは正しくても400を返す()
    {
        // Arrange：登録を始めて、有効期限を直接1秒前にしておく
        var email = TestUsers.UniqueEmail();
        var code = await StartRegistrationAsync(email);
        var (scope, db) = OpenDb();
        using (scope)
        {
            await db.PendingRegistrations
                .Where(p => p.Email == email)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.ExpiresAt, DateTime.UtcNow.AddSeconds(-1)));
        }

        // Act
        var response = await VerifyAsync(email, code);

        // Assert
        await AssertInvalidCodeAsync(response, email);
    }

    [Fact]
    public async Task 一度使ったコードでは二回目の登録はできない()
    {
        // Arrange
        var email = TestUsers.UniqueEmail();
        var code = await StartRegistrationAsync(email);
        Assert.Equal(HttpStatusCode.Created, (await VerifyAsync(email, code)).StatusCode);

        // Act：同じコードで、別のパスワードでもう一度送る
        var response = await VerifyAsync(email, code, password: TestUsers.Password + "-second");

        // Assert：確認前の登録は消えているので使えない。ユーザーは1人のまま、最初のパスワードのまま
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("invalid_verification_code", await response.ReadErrorCodeAsync());
        var login = await _client.PostAsJsonAsync("/api/auth/login", new { email, password = TestUsers.Password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    [Fact]
    public async Task 同じコードで同時に確認しても登録できるのは1件だけ()
    {
        // Arrange
        var email = TestUsers.UniqueEmail();
        var code = await StartRegistrationAsync(email);

        // Act：正しいコードを5件、待たずに同時に送る
        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => VerifyAsync(email, code)));

        // Assert：201 は1件だけで、残りは 400
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.All(responses.Where(r => r.StatusCode != HttpStatusCode.Created),
            r => Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode));
    }

    [Fact]
    public async Task 別のメールアドレスに届いたコードでは登録できない()
    {
        // Arrange：2人が登録を始める
        var alice = TestUsers.UniqueEmail();
        var bob = TestUsers.UniqueEmail();
        var aliceCode = await StartRegistrationAsync(alice);
        var bobCode = await StartRegistrationAsync(bob);

        // 乱数でたまたま同じコードになったときは確かめられないので飛ばす（100万分の1）
        if (aliceCode == bobCode)
        {
            return;
        }

        // Act：bob のアドレスに、alice に届いたコードを入力する
        var response = await VerifyAsync(bob, aliceCode);

        // Assert
        await AssertInvalidCodeAsync(response, bob);
    }

    [Fact]
    public async Task 登録を始めていないメールアドレスと登録済みのメールアドレスはコードが違うときと同じ応答を返す()
    {
        // Arrange：① 登録を始めていないアドレス ② 登録済みのアドレス ③ 登録を始めたが、コードが違う
        var notStarted = TestUsers.UniqueEmail();
        var registered = TestUsers.UniqueEmail();
        await TestUsers.RegisterAsync(_factory, registered);
        var started = TestUsers.UniqueEmail();
        var code = await StartRegistrationAsync(started);

        // Act
        var responses = new[]
        {
            await VerifyAsync(notStarted, "123456"),
            await VerifyAsync(registered, "123456"),
            await VerifyAsync(started, WrongCode(code)),
        };

        // Assert：3つとも同じステータス・同じエラーコード・同じ説明
        // （違いがあると、「確認前の登録が無い」から登録済みかどうかが分かってしまう）
        Assert.All(responses, r => Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode));
        var codes = await Task.WhenAll(responses.Select(r => r.ReadErrorCodeAsync()));
        Assert.All(codes, c => Assert.Equal("invalid_verification_code", c));
        var details = await Task.WhenAll(responses.Select(r => r.ReadDetailAsync()));
        Assert.Single(details.Distinct());
    }

    [Theory]
    [InlineData(15)]  // 下限ちょうど
    [InlineData(128)] // 上限ちょうど
    public async Task パスワードが15文字以上128文字以下なら登録できる(int length)
    {
        // Arrange
        var email = TestUsers.UniqueEmail();
        var code = await StartRegistrationAsync(email);

        // Act：記号や数字を含まない、同じ文字だけのパスワードでもよい（種類のルールは付けない）
        var response = await VerifyAsync(email, code, password: new string('a', length));

        // Assert
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Theory]
    [InlineData(14)]  // 下限より1文字短い
    [InlineData(129)] // 上限より1文字長い
    public async Task パスワードが15文字未満か128文字を超えると400を返し試した回数を減らさない(int length)
    {
        // Arrange
        var email = TestUsers.UniqueEmail();
        var code = await StartRegistrationAsync(email);

        // Act
        var response = await VerifyAsync(email, code, password: new string('a', length));

        // Assert：入力チェックで弾かれ、コードは試していない
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation_failed", await response.ReadErrorCodeAsync());
        Assert.Equal(0, (await FindPendingAsync(email))!.AttemptCount);
    }

    [Theory]
    [InlineData("12345")]   // 5桁
    [InlineData("1234567")] // 7桁
    [InlineData("12345a")]  // 数字以外
    [InlineData("１２３４５６")] // 全角数字（\d だと通ってしまう）
    [InlineData("")]        // 空
    public async Task コードが6桁の半角数字でないと400のvalidation_failedを返す(string code)
    {
        // Act
        var response = await VerifyAsync(TestUsers.UniqueEmail(), code);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation_failed", await response.ReadErrorCodeAsync());
    }

    [Theory]
    [InlineData("")]    // 表示名が空
    [InlineData("   ")] // 表示名が空白だけ
    public async Task 表示名が空か空白だけなら400を返す(string displayName)
    {
        // Arrange
        var email = TestUsers.UniqueEmail();
        var code = await StartRegistrationAsync(email);

        // Act
        var response = await VerifyAsync(email, code, displayName: displayName);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation_failed", await response.ReadErrorCodeAsync());
    }

    [Fact]
    public async Task 表示名はほかのユーザーと同じでも登録できる()
    {
        // Act：同じ表示名で2人登録する
        await TestUsers.RegisterAsync(_factory, TestUsers.UniqueEmail(), "同じ名前");
        var second = await TestUsers.RegisterAsync(_factory, TestUsers.UniqueEmail(), "同じ名前");

        // Assert：表示名は一意にしない（ログインID はメールアドレスで見分ける）
        Assert.Equal("同じ名前", second.DisplayName);
    }
}
