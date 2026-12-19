using System.ComponentModel.DataAnnotations;

namespace PerfumeReview.Api.Dtos;

// レビューの更新の入力
public record UpdateReviewRequest
{
    // 評価（1〜5）
    [Range(1, 5)]
    public short Rating { get; init; }
    // レビュー本文
    [Required]
    public string Comment { get; init; } = "";
}
