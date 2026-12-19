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
    }
}
