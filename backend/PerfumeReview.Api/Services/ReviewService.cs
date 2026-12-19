using PerfumeReview.Api.Common;
using PerfumeReview.Api.Domain;
using PerfumeReview.Api.Dtos;
using PerfumeReview.Api.Repositories;

namespace PerfumeReview.Api.Services;

// レビューの業務ルールを扱う。DB には IReviewRepository を通してだけアクセスする。
// 想定内の失敗（見つからないなど）は Result で返し、HTTP でどう表すかは Controller に任せる
public class ReviewService
{
    private readonly IReviewRepository _repository;

    public ReviewService(IReviewRepository repository) => _repository = repository;

    // 処方版のレビュー一覧。処方版が存在しない・アーカイブ済みなら FragranceVersionNotFound
    public async Task<Result<List<ReviewResponse>>> ListByFragranceVersionIdAsync(long fragranceVersionId)
    {
        // 処方版が見えなければ失敗を返す
        if (!await _repository.IsFragranceVersionVisibleAsync(fragranceVersionId))
        {
            return Result<List<ReviewResponse>>.Failure(ReviewErrors.FragranceVersionNotFound);
        }

        var reviews = await _repository.ListByFragranceVersionIdAsync(fragranceVersionId);

        // エンティティの一覧を DTO の一覧に変換する
        return Result<List<ReviewResponse>>.Success(reviews.Select(r => ToResponse(r)).ToList());
    }

    // レビューの詳細。レビューが存在しない、または処方版がアーカイブ済みなら ReviewNotFound
    public async Task<Result<ReviewResponse>> FindByIdAsync(long id)
    {
        var review = await _repository.FindByIdAsync(id);

        // レビューが存在しなければ失敗を返す
        if (review == null)
        {
            return Result<ReviewResponse>.Failure(ReviewErrors.ReviewNotFound);
        }

        // レビューの処方版が見えなければ失敗を返す（存在しない場合と区別しない）
        if (!await _repository.IsFragranceVersionVisibleAsync(review.FragranceVersionId))
        {
            return Result<ReviewResponse>.Failure(ReviewErrors.ReviewNotFound);
        }

        return Result<ReviewResponse>.Success(ToResponse(review));
    }

    // レビューを投稿する。処方版が存在しない・アーカイブ済みなら FragranceVersionNotFound
    public async Task<Result<ReviewResponse>> CreateAsync(long fragranceVersionId, CreateReviewRequest request)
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
            return Result<ReviewResponse>.Failure(ReviewErrors.FragranceVersionNotFound);
        }

        // 追加後の review には、DB が振った ID と作成日時・更新日時が入っている
        return Result<ReviewResponse>.Success(ToResponse(review));
    }

    // レビューを更新する。レビューが存在しない、または処方版がアーカイブ済みなら ReviewNotFound
    public async Task<Result<ReviewResponse>> UpdateAsync(long id, UpdateReviewRequest request)
    {
        // DTO を Repository に渡さず、更新する値だけを渡す
        var review = await _repository.UpdateIfFragranceVersionVisibleAsync(id, request.Rating, request.Comment);

        // レビューが存在しないか、処方版が見えなければ更新されない
        if (review == null)
        {
            return Result<ReviewResponse>.Failure(ReviewErrors.ReviewNotFound);
        }

        // 更新後の review には、新しい更新日時が入っている
        return Result<ReviewResponse>.Success(ToResponse(review));
    }

    // レビューを削除する。レビューが存在しない、または処方版がアーカイブ済みなら ReviewNotFound
    public async Task<Result> DeleteAsync(long id)
    {
        // レビューが存在しないか、処方版が見えなければ削除されない
        if (!await _repository.DeleteIfFragranceVersionVisibleAsync(id))
        {
            return Result.Failure(ReviewErrors.ReviewNotFound);
        }

        return Result.Success();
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
