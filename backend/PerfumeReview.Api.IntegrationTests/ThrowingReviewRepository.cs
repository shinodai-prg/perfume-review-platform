using PerfumeReview.Api.Domain;
using PerfumeReview.Api.Repositories;

namespace PerfumeReview.Api.IntegrationTests;

// どのメソッドを呼んでも例外を投げる、テスト用の偽物の Repository。
// DB が落ちたときのような「予期しない例外」を起こすために使う
public class ThrowingReviewRepository : IReviewRepository
{
    // 本文に漏れていないかを確かめるため、目立つメッセージにしておく
    public const string SecretMessage = "テスト用の秘密のメッセージ";

    public Task<Review?> FindByIdAsync(long id) => throw new InvalidOperationException(SecretMessage);
    public Task<List<Review>> ListByFragranceVersionIdAsync(long fragranceVersionId) => throw new InvalidOperationException(SecretMessage);
    public Task<bool> IsFragranceVersionVisibleAsync(long fragranceVersionId) => throw new InvalidOperationException(SecretMessage);
    public Task<bool> AddIfFragranceVersionVisibleAsync(Review review) => throw new InvalidOperationException(SecretMessage);
    public Task<Review?> UpdateIfFragranceVersionVisibleAsync(long id, short rating, string comment) => throw new InvalidOperationException(SecretMessage);
    public Task<bool> DeleteIfFragranceVersionVisibleAsync(long id) => throw new InvalidOperationException(SecretMessage);
}
