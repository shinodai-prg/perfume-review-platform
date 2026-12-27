namespace PerfumeReview.Api.Dtos;

// ログインに成功したときに返す内容（OAuth 2.0 のトークンの応答に近い形）。
// AccessToken は Authorization: Bearer <AccessToken> の形で送る。ExpiresIn は有効期限までの秒数
public record LoginResponse(
    string AccessToken,
    string TokenType,
    int ExpiresIn);
