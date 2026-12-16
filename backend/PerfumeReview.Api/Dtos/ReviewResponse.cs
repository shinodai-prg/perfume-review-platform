namespace PerfumeReview.Api.Dtos;

// レビューの一覧・詳細で返す内容
public record ReviewResponse(
    long Id,
    long FragranceVersionId,
    short Rating,
    string Comment,
    string ReviewerName,
    DateTime CreatedAt,
    DateTime UpdatedAt);
