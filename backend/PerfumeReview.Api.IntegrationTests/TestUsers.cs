using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using PerfumeReview.Api.Dtos;

namespace PerfumeReview.Api.IntegrationTests;

// テストで、ユーザーの登録とログインを API 経由で行うための部品
public static class TestUsers
{
    // テストで使うパスワード（長さのルール15〜128文字を満たす値）
    public const string Password = "kinmokusei-no-kaori";

    // テストどうしでメールアドレスがぶつからないように、毎回違うアドレスを作る（DB はクラスの中で共有するため）
    public static string UniqueEmail() => $"user-{Guid.NewGuid():N}@example.com";

    // 新しいユーザーを登録し、登録した内容を返す。
    // 登録は2段階（ADR0008）：① メールアドレスを送る → 偽物のメール送信からコードを取り出す → ② コードとパスワードを送る
    public static async Task<UserResponse> RegisterAsync(
        CustomWebApplicationFactory factory, string email, string displayName = "金木犀")
    {
        var tokens = await RegisterForTokensAsync(factory, email, displayName);

        // ② の応答はトークンだけなので、登録した内容は本人の情報の API で取る
        var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/users/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
        var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<UserResponse>())!;
    }

    // 新しいユーザーを登録し、② の応答（Access Token と Refresh Token）をそのまま返す
    public static async Task<TokenResponse> RegisterForTokensAsync(
        CustomWebApplicationFactory factory, string email, string displayName = "金木犀", string password = Password)
    {
        var client = factory.CreateClient();

        var register = await client.PostAsJsonAsync("/api/auth/register", new { email });
        Assert.Equal(HttpStatusCode.Accepted, register.StatusCode);

        var code = factory.EmailSender.LatestCodeFor(email);
        var verify = await client.PostAsJsonAsync("/api/auth/verify-email",
            new { email, code, password, displayName });
        Assert.Equal(HttpStatusCode.Created, verify.StatusCode);
        return (await verify.Content.ReadFromJsonAsync<TokenResponse>())!;
    }

    // ログインして、Access Token を返す
    public static async Task<string> LoginAsync(HttpClient client, string email)
        => (await LoginForTokensAsync(client, email)).AccessToken;

    // ログインして、応答（Access Token と Refresh Token）をそのまま返す
    public static async Task<TokenResponse> LoginForTokensAsync(HttpClient client, string email)
    {
        var response = await client.PostAsJsonAsync("/api/auth/login", new { email, password = Password });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<TokenResponse>())!;
    }

    // 新しいユーザーを登録してログインし、ログインの応答を返す
    public static async Task<TokenResponse> RegisterAndLoginAsync(CustomWebApplicationFactory factory)
    {
        var email = UniqueEmail();
        await RegisterForTokensAsync(factory, email);
        return await LoginForTokensAsync(factory.CreateClient(), email);
    }
}
