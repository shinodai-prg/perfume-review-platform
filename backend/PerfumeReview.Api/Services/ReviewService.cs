using PerfumeReview.Api.Domain;
using PerfumeReview.Api.Dtos;
using PerfumeReview.Api.Repositories;

namespace PerfumeReview.Api.Services;

// レビューの業務ルールを扱う。DB には IReviewRepository を通してだけアクセスする
public class ReviewService
{
    private readonly IReviewRepository _repository;

    public ReviewService(IReviewRepository repository) => _repository = repository;

    // 処方版のレビュー一覧。処方版が存在しない・アーカイブ済みなら null
    public async Task<List<ReviewResponse>?> ListByFragranceVersionIdAsync(long fragranceVersionId)
    {
        // 処方版が見えなければ null を返す
        if (!await _repository.IsFragranceVersionVisibleAsync(fragranceVersionId))
        {
            return null;
        }

        var reviews = await _repository.ListByFragranceVersionIdAsync(fragranceVersionId);

        // エンティティの一覧を DTO の一覧に変換する
        return reviews.Select(r => ToResponse(r)).ToList();
    }

    // レビューの詳細。レビューが存在しない、または処方版がアーカイブ済みなら null
    public async Task<ReviewResponse?> FindByIdAsync(long id)
    {
        var review = await _repository.FindByIdAsync(id);

        // レビューが存在しなければ null を返す
        if (review == null)
        {
            return null;
        }

        // レビューの処方版が見えなければ null を返す
        if (!await _repository.IsFragranceVersionVisibleAsync(review.FragranceVersionId))
        {
            return null;
        }

        return ToResponse(review);
    }

    // レビューを投稿する。処方版が存在しない・アーカイブ済みなら null
    public async Task<ReviewResponse?> CreateAsync(long fragranceVersionId, CreateReviewRequest request)
    {
        // 受け取った内容から、保存するエンティティを作る（ID と日時は設定しない）
        var review = new Review
        {
            FragranceVersionId = fragranceVersionId,
            Rating = request.Rating,
            Comment = request.Comment,
            ReviewerName = request.ReviewerName,
        };

        // 処方版が見えなければ追加されない
        if (!await _repository.AddIfFragranceVersionVisibleAsync(review))
        {
            return null;
        }

        // 追加後の review には、DB が振った ID と作成日時・更新日時が入っている
        return ToResponse(review);
    }

    // エンティティを DTO に変換する
    private static ReviewResponse ToResponse(Review review)
        => new ReviewResponse(
            review.Id,
            review.FragranceVersionId,
            review.Rating,
            review.Comment,
            review.ReviewerName,
            review.CreatedAt,
            review.UpdatedAt);
}
