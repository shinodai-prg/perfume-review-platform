using System.Text.Json;

namespace PerfumeReview.Api.IntegrationTests;

// Problem Details のレスポンスを読むための、テスト用の拡張メソッド
public static class ProblemDetailsReader
{
    // 本文の JSON から、拡張フィールドの code を読む。無ければ null
    public static async Task<string?> ReadErrorCodeAsync(this HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        using var json = JsonDocument.Parse(body);

        return json.RootElement.TryGetProperty("code", out var code) ? code.GetString() : null;
    }
}
