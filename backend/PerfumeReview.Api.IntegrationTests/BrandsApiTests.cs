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

    [Theory]
    [InlineData("{0}")]                // まったく同じ
    [InlineData("  {0}  ")]            // 前後に空白
    [InlineData("Maison  \t {1}")]     // 途中の空白が連続（タブを含む）
    [InlineData("MAISON {1}")]         // 大文字小文字だけが違う
    public async Task 表記ゆれを含めて同じ名前のブランドを登録すると409を返す(string duplicateFormat)
    {
        // Arrange：「Maison <GUID>」を先に登録しておく
        var id = Guid.NewGuid().ToString("N");
        var name = $"Maison {id}";
        var first = await _client.PostAsJsonAsync("/api/brands", new { name });
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        // Act：表記ゆれのある名前で、もう一度登録する（{0} は元の名前、{1} は GUID の部分）
        var duplicate = string.Format(duplicateFormat, name, id);
        var response = await _client.PostAsJsonAsync("/api/brands", new { name = duplicate });

        // Assert：ステータスコードが409で、Problem Details の本文にエラーコード brand_name_duplicated が入っている
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("brand_name_duplicated", await response.ReadErrorCodeAsync());
    }

    [Fact]
    public async Task 同じ名前のブランドを同時に登録すると1件だけ201で残りは409を返す()
    {
        // Arrange：表記ゆれのある同じ名前を2つ用意する
        var name = UniqueBrandName();
        var names = new[] { name, $" {name.ToUpperInvariant()} " };

        // Act：2つのリクエストを、待たずに同時に送る。
        // 先に調べてから追加する方法だと、両方が「まだ無い」と判断して両方とも追加に進んでしまう場面
        var responses = await Task.WhenAll(names.Select(n => _client.PostAsJsonAsync("/api/brands", new { name = n })));

        // Assert：DB の一意インデックスがどちらか一方を止めるので、201と409が1件ずつになる（どちらが先かは決まらない）
        var statusCodes = responses.Select(r => r.StatusCode).Order().ToArray();
        Assert.Equal([HttpStatusCode.Created, HttpStatusCode.Conflict], statusCodes);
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
