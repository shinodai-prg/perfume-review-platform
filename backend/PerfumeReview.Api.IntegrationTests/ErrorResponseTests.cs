using System.Net;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using PerfumeReview.Api.Repositories;

namespace PerfumeReview.Api.IntegrationTests;

// エラーレスポンスの形を確かめる統合テスト
public class ErrorResponseTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public ErrorResponseTests(CustomWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task 予期しない例外が起きるとProblemDetailsの500を返し例外の詳細は返さない()
    {
        // Arrange：IReviewRepository を、例外を投げる偽物に差し替えた API を作る。
        // ConfigureTestServices は Program.cs の登録の後に実行され、後から登録した方が使われる
        var client = _factory
            .WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
                services.AddScoped<IReviewRepository, ThrowingReviewRepository>()))
            .CreateClient();

        // Act：ID が1のレビューを GET する（偽物の FindByIdAsync が例外を投げる）
        var response = await client.GetAsync("/api/reviews/1");

        // Assert：ステータスコードが500
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);

        // Assert：本文の種類が application/problem+json
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        // Assert：本文に例外のメッセージが含まれていない
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain(ThrowingReviewRepository.SecretMessage, body);
    }
}
