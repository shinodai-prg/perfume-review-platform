namespace PerfumeReview.Api.Dtos;

// ログインと、Refresh Token での更新に成功したときに返す内容（OAuth 2.0 のトークンの応答に近い形）。
// AccessToken は Authorization: Bearer <AccessToken> の形で送る。ExpiresIn は Access Token の有効期限までの秒数。
// RefreshToken は、Access Token の期限が切れたら POST /api/auth/refresh に送る。本文で渡すのは、今はフロントエンドが無いため（ADR0006）
public record TokenResponse(
    string AccessToken,
    string TokenType,
    int ExpiresIn,
    string RefreshToken);
