using System.Text.Json;

namespace PerfumeReview.Api.IntegrationTests;

// Problem Details のレスポンスを読むための、テスト用の拡張メソッド
public static class ProblemDetailsReader
{
    // 本文の JSON から、拡張フィールドの code を読む。無ければ null
    public static Task<string?> ReadErrorCodeAsync(this HttpResponseMessage response) =>
        response.ReadStringPropertyAsync("code");

    // 本文の JSON から、拡張フィールドの traceId を読む。無ければ null
    public static Task<string?> ReadTraceIdAsync(this HttpResponseMessage response) =>
        response.ReadStringPropertyAsync("traceId");

    private static async Task<string?> ReadStringPropertyAsync(this HttpResponseMessage response, string name)
    {
        var body = await response.Content.ReadAsStringAsync();
        using var json = JsonDocument.Parse(body);

        return json.RootElement.TryGetProperty(name, out var value) ? value.GetString() : null;
    }
}
