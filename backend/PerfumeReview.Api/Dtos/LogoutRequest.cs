using System.ComponentModel.DataAnnotations;

namespace PerfumeReview.Api.Dtos;

// ログアウトで受け取る内容
public record LogoutRequest
{
    // ログインか、前回の更新で受け取った Refresh Token。この系列を止める
    [Required]
    public string RefreshToken { get; init; } = "";
}
