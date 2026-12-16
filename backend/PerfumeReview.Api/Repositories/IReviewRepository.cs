using PerfumeReview.Api.Domain;

namespace PerfumeReview.Api.Repositories;

// レビューの読み書きの約束。Service はこのインターフェースだけに依存する
public interface IReviewRepository
{
    // ID でレビューを1件取得する。見つからなければ null
    public Task<Review?> FindByIdAsync(long id);

    // 処方版のレビューを新着順で取得する
    public Task<List<Review>> ListByFragranceVersionIdAsync(long fragranceVersionId);

    // 処方版が存在し、アーカイブされていないか（一般利用者に見せてよいか）
    public Task<bool> IsFragranceVersionVisibleAsync(long fragranceVersionId);
}
