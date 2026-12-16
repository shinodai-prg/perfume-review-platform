using System.ComponentModel.DataAnnotations;

namespace PerfumeReview.Api.Dtos;

// レビューの投稿で受け取る内容。ID・処方版・日時はサーバーが決めるので受け取らない
public record CreateReviewRequest
{
    // 評価（1〜5）
    [Range(1, 5)]
    public short Rating { get; init; }

    // レビュー本文
    [Required]
    public string Comment { get; init; } = "";

    // 投稿者名（Phase1 の暫定）
    [Required]
    public string ReviewerName { get; init; } = "";
}
