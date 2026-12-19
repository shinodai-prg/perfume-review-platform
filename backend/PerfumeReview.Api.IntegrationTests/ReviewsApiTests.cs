using System.Net;

namespace PerfumeReview.Api.IntegrationTests;

// レビュー API の統合テスト。このクラスのテストは、PostgreSQL のコンテナを1つ共有する
public class ReviewsApiTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;

    // xUnit が CustomWebApplicationFactory を1つ作って渡してくれる。
    // CreateClient() で、メモリ上の API（TestServer）につながる HttpClient を作る
    public ReviewsApiTests(CustomWebApplicationFactory factory) => _client = factory.CreateClient();

    [Fact]
    public async Task 存在しないIDのレビューを取得すると404を返す()
    {
        // Arrange：DB は空なので、どの ID でも存在しない

        // Act：ID が999のレビューを GET する
        var response = await _client.GetAsync("/api/reviews/999");

        // Assert：ステータスコードが404であることを確かめる
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);

        // Assert：エラーコードが review_not_found（Service が返した業務の理由）
        Assert.Equal("review_not_found", await response.ReadErrorCodeAsync());
    }

    [Fact]
    public async Task 存在しない処方版のレビュー一覧を取得すると404を返す()
    {
        // Arrange：DB は空なので、どの ID でも処方版は存在しない

        // Act：ID が999の処方版のレビュー一覧を GET する
        var response = await _client.GetAsync("/api/fragrance-versions/999/reviews");

        // Assert：ステータスコードが404であることを確かめる
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);

        // Assert：エラーコードが fragrance_version_not_found（Service が返した業務の理由）
        Assert.Equal("fragrance_version_not_found", await response.ReadErrorCodeAsync());
    }

    [Fact]
    public async Task 数値でないIDのレビューを取得するとProblemDetailsの404を返す()
    {
        // Act：ID が abc のレビューを GET する。{id:long} に合わないので、Controller まで届かない
        var response = await _client.GetAsync("/api/reviews/abc");

        // Assert：ステータスコードが404であることを確かめる
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);

        // Assert：本文の種類が application/problem+json であることを確かめる（本文が空なら null になる）
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        // Assert：エラーコードが route_not_found（エンドポイントが見つからない404）
        Assert.Equal("route_not_found", await response.ReadErrorCodeAsync());
    }
}
