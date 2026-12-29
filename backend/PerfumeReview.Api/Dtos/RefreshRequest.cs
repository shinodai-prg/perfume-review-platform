using System.ComponentModel.DataAnnotations;

namespace PerfumeReview.Api.Dtos;

// Refresh Token での更新で受け取る内容
public record RefreshRequest
{
    // ログインか、前回の更新で受け取った Refresh Token
    [Required]
    public string RefreshToken { get; init; } = "";
}
