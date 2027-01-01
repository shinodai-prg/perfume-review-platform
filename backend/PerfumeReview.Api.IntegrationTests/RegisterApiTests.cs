using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PerfumeReview.Api.Data;
using PerfumeReview.Api.Domain;
using PerfumeReview.Api.Dtos;

namespace PerfumeReview.Api.IntegrationTests;

// 登録・ログイン API の統合テスト。このクラスのテストは、PostgreSQL のコンテナを1つ共有する
public class AuthApiTests : IClassFixture<CustomWebApplicationFactory>
{
    private const string RegisterUrl = "/api/auth/register";

    // テストで使うパスワード（長さのルール15〜128文字を満たす値）
    private const string ValidPassword = "kinmokusei-no-kaori";

    private readonly CustomWebApplicationFactory _factory;
    private readonly HttpClient _client;

    public AuthApiTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    // テストどうしでメールアドレスがぶつからないように、毎回違うアドレスを作る（DB はクラスの中で共有するため）
    private static string UniqueEmail() => $"user-{Guid.NewGuid():N}@example.com";

    [Fact]
    public async Task ユーザーを登録すると201と本文を返し本文にパスワードを含めない()
    {
        // Arrange
        var email = UniqueEmail();

        // Act
        var response = await _client.PostAsJsonAsync(RegisterUrl,
            new { email, password = ValidPassword, displayName = "金木犀" });

        // Assert：ステータスコードが201
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        // Assert：本文に、DB が振ったIDと入力した内容が入っている
        var created = await response.Content.ReadFromJsonAsync<UserResponse>();
        Assert.NotNull(created);
        Assert.True(created.Id > 0);
        Assert.Equal(email, created.Email);
        Assert.Equal("金木犀", created.DisplayName);

        // Assert：本文に、パスワードもハッシュも含まれていない（DTO に無い項目も、JSON の文字列で確かめる）
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain(ValidPassword, body);
        Assert.DoesNotContain("password", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task パスワードは平文ではなくハッシュで保存され元のパスワードで検証できる()
    {
        // Arrange
        var email = UniqueEmail();

        // Act
        var response = await _client.PostAsJsonAsync(RegisterUrl,
            new { email, password = ValidPassword, displayName = "金木犀" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<UserResponse>();

        // DB に保存された値を、API を通さずに直接読む
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = await db.Users.AsNoTracking().SingleAsync(u => u.Id == created!.Id);

        // Assert：平文のまま保存されていない
        Assert.NotEqual(ValidPassword, user.PasswordHash);
        Assert.DoesNotContain(ValidPassword, user.PasswordHash);

        // Assert：保存されたハッシュは、元のパスワードで検証が通り、違うパスワードでは通らない
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();
        Assert.Equal(PasswordVerificationResult.Success,
            hasher.VerifyHashedPassword(user, user.PasswordHash, ValidPassword));
        Assert.Equal(PasswordVerificationResult.Failed,
            hasher.VerifyHashedPassword(user, user.PasswordHash, ValidPassword + "x"));
    }

    [Fact]
    public async Task 同じパスワードでもユーザーごとに違うハッシュで保存される()
    {
        // Act：同じパスワードで2人登録する
        var first = await _client.PostAsJsonAsync(RegisterUrl,
            new { email = UniqueEmail(), password = ValidPassword, displayName = "一人目" });
        var second = await _client.PostAsJsonAsync(RegisterUrl,
            new { email = UniqueEmail(), password = ValidPassword, displayName = "二人目" });
        var firstId = (await first.Content.ReadFromJsonAsync<UserResponse>())!.Id;
        var secondId = (await second.Content.ReadFromJsonAsync<UserResponse>())!.Id;

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hashes = await db.Users.AsNoTracking()
            .Where(u => u.Id == firstId || u.Id == secondId)
            .Select(u => u.PasswordHash)
            .ToListAsync();

        // Assert：ソルトが1人ずつ違うので、ハッシュも違う
        Assert.Equal(2, hashes.Count);
        Assert.NotEqual(hashes[0], hashes[1]);
    }

    [Theory]
    [InlineData("{0}")]           // まったく同じ
    [InlineData("{1}@EXAMPLE.COM")] // ドメインだけ大文字
    [InlineData("{2}@example.com")] // @ より前だけ大文字
    public async Task 大文字小文字の違いを含めて同じメールアドレスで登録すると409を返す(string duplicateFormat)
    {
        // Arrange：「user-<GUID>@example.com」を先に登録しておく
        var email = UniqueEmail();
        var local = email.Split('@')[0];
        var first = await _client.PostAsJsonAsync(RegisterUrl,
            new { email, password = ValidPassword, displayName = "金木犀" });
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        // Act：大文字小文字だけが違うアドレスで、もう一度登録する
        var duplicate = string.Format(duplicateFormat, email, local, local.ToUpperInvariant());
        var response = await _client.PostAsJsonAsync(RegisterUrl,
            new { email = duplicate, password = ValidPassword, displayName = "銀木犀" });

        // Assert：ステータスコードが409で、エラーコードが user_email_duplicated
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("user_email_duplicated", await response.ReadErrorCodeAsync());
    }

    [Fact]
    public async Task 同じメールアドレスで同時に登録すると1件だけ201で残りは409を返す()
    {
        // Arrange：大文字小文字だけが違う、同じメールアドレスを2つ用意する
        var email = UniqueEmail();
        var emails = new[] { email, email.ToUpperInvariant() };

        // Act：2つのリクエストを、待たずに同時に送る
        var responses = await Task.WhenAll(emails.Select(e =>
            _client.PostAsJsonAsync(RegisterUrl, new { email = e, password = ValidPassword, displayName = "金木犀" })));

        // Assert：DB の一意インデックスがどちらか一方を止めるので、201と409が1件ずつになる
        var statusCodes = responses.Select(r => r.StatusCode).Order().ToArray();
        Assert.Equal([HttpStatusCode.Created, HttpStatusCode.Conflict], statusCodes);
    }

    [Fact]
    public async Task 表示名はほかのユーザーと同じでも登録できる()
    {
        // Act：同じ表示名で2人登録する
        var first = await _client.PostAsJsonAsync(RegisterUrl,
            new { email = UniqueEmail(), password = ValidPassword, displayName = "同じ名前" });
        var second = await _client.PostAsJsonAsync(RegisterUrl,
            new { email = UniqueEmail(), password = ValidPassword, displayName = "同じ名前" });

        // Assert：表示名は一意にしない（ログインID はメールアドレスで見分ける）
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
    }

    [Theory]
    [InlineData(15)]  // 下限ちょうど
    [InlineData(128)] // 上限ちょうど
    public async Task パスワードが15文字以上128文字以下なら登録できる(int length)
    {
        // Act：記号や数字を含まない、同じ文字だけのパスワードでもよい（種類のルールは付けない）
        var response = await _client.PostAsJsonAsync(RegisterUrl,
            new { email = UniqueEmail(), password = new string('a', length), displayName = "金木犀" });

        // Assert
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Theory]
    [InlineData(14)]  // 下限より1文字短い
    [InlineData(129)] // 上限より1文字長い
    public async Task パスワードが15文字未満か128文字を超えると400を返す(int length)
    {
        // Act
        var response = await _client.PostAsJsonAsync(RegisterUrl,
            new { email = UniqueEmail(), password = new string('a', length), displayName = "金木犀" });

        // Assert：入力チェックで弾かれる
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation_failed", await response.ReadErrorCodeAsync());
    }

    [Theory]
    [InlineData("", ValidPassword, "金木犀")]                 // メールアドレスが空
    [InlineData("not-an-email", ValidPassword, "金木犀")]     // メールアドレスの形ではない
    [InlineData("user@example.com", "", "金木犀")]            // パスワードが空
    [InlineData("user@example.com", ValidPassword, "")]       // 表示名が空
    [InlineData("user@example.com", ValidPassword, "   ")]    // 表示名が空白だけ
    public async Task 入力が足りないユーザーを登録すると400を返す(string email, string password, string displayName)
    {
        // Act
        var response = await _client.PostAsJsonAsync(RegisterUrl, new { email, password, displayName });

        // Assert：入力チェックで弾かれる
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation_failed", await response.ReadErrorCodeAsync());
    }
}
