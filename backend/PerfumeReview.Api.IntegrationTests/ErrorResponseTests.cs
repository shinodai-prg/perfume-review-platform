using System.Net;
using System.Net.Http.Json;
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

        // Assert：エラーコードが internal_error
        Assert.Equal("internal_error", await response.ReadErrorCodeAsync());
    }

    [Fact]
    public async Task 入力が正しくないレビューを投稿するとProblemDetailsの400を返す()
    {
        // Arrange：rating は1〜5なので、9は入力チェックで弾かれる
        var client = _factory.CreateClient();
        var request = new { rating = 9, comment = "良い香り", reviewerName = "テスト" };

        // Act：レビューを投稿する。入力チェックは Controller の処理の前に行われるので、処方版が無くても400になる
        var response = await client.PostAsJsonAsync("/api/fragrance-versions/1/reviews", request);

        // Assert：ステータスコードが400
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        // Assert：本文の種類が application/problem+json
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        // Assert：エラーコードが validation_failed
        Assert.Equal("validation_failed", await response.ReadErrorCodeAsync());
    }
}
