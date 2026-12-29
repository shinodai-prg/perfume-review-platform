using System.Net;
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

    // 新しいユーザーを登録し、登録した内容を返す
    public static async Task<UserResponse> RegisterAsync(HttpClient client, string email, string displayName = "金木犀")
    {
        var response = await client.PostAsJsonAsync("/api/auth/register", new { email, password = Password, displayName });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<UserResponse>())!;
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

    // 新しいユーザーを登録してログインし、応答を返す
    public static async Task<TokenResponse> RegisterAndLoginAsync(HttpClient client)
    {
        var email = UniqueEmail();
        await RegisterAsync(client, email);
        return await LoginForTokensAsync(client, email);
    }
}
