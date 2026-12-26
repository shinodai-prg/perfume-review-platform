namespace PerfumeReview.Api.Dtos;

// ユーザーの情報として返す内容。パスワードのハッシュは、どの API でも返さない
public record UserResponse(
    long Id,
    string Email,
    string DisplayName);
