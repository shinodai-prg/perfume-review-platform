using System.Net;
using System.Net.Http.Json;
using PerfumeReview.Api.Dtos;

namespace PerfumeReview.Api.IntegrationTests;

// ブランド API の統合テスト。このクラスのテストは、PostgreSQL のコンテナを1つ共有する
public class BrandsApiTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;

    public BrandsApiTests(CustomWebApplicationFactory factory) => _client = factory.CreateClient();

    // テストどうしで名前がぶつからないように、毎回違うブランド名を作る（DB はクラスの中で共有するため）
    private static string UniqueBrandName() => $"Brand {Guid.NewGuid():N}";

    [Fact]
    public async Task ブランドを登録すると201とLocationを返しLocationから同じブランドを取得できる()
    {
        // Arrange
        var name = UniqueBrandName();

        // Act：ブランドを登録する
        var response = await _client.PostAsJsonAsync("/api/brands", new { name });

        // Assert：ステータスコードが201
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        // Assert：本文に、DB が振った ID と入力した名前が入っている
        var created = await response.Content.ReadFromJsonAsync<BrandResponse>();
        Assert.NotNull(created);
        Assert.True(created.Id > 0);
        Assert.Equal(name, created.Name);

        // Assert：Location ヘッダーが、登録したブランドの詳細を指している
        Assert.NotNull(response.Headers.Location);
        var fetched = await _client.GetFromJsonAsync<BrandResponse>(response.Headers.Location);
        Assert.Equal(created, fetched);
    }

    [Fact]
    public async Task ブランド名は入力されたままの形で保存される()
    {
        // Arrange：前後と途中に空白があり、大文字小文字が混ざった名前
        var name = $"  {UniqueBrandName()}  EAU  ";

        // Act
        var response = await _client.PostAsJsonAsync("/api/brands", new { name });

        // Assert：比較用の変換（小文字化・空白の詰め）はせず、表示用に元の入力を残す
        var created = await response.Content.ReadFromJsonAsync<BrandResponse>();
        Assert.Equal(name, created?.Name);
    }

    [Theory]
    [InlineData("")]    // 空文字
    [InlineData("   ")] // 空白だけ
    public async Task 名前が空のブランドを登録すると400を返す(string name)
    {
        // Act
        var response = await _client.PostAsJsonAsync("/api/brands", new { name });

        // Assert：入力チェックで弾かれる
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation_failed", await response.ReadErrorCodeAsync());
    }

    [Fact]
    public async Task 存在しないIDのブランドを取得すると404を返す()
    {
        // Act：テストでは long の最大値の ID のブランドは作らない
        var response = await _client.GetAsync($"/api/brands/{long.MaxValue}");

        // Assert：ステータスコードが404で、エラーコードが brand_not_found
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("brand_not_found", await response.ReadErrorCodeAsync());
    }
}
