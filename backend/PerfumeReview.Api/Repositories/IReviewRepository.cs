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

    // 処方版が存在し、アーカイブされていなければ、レビューを追加する。追加できたら true
    // アーカイブとの同時実行に備えて、処方版の行をロックしてから確かめる
    public Task<bool> AddIfFragranceVersionVisibleAsync(Review review);

    // 処方版が存在し、アーカイブされていなければ、レビューを更新する。
    // 更新できたら更新後のレビュー、レビューが存在しないか、版が見えなければ null
    // 同じレビューへの同時の更新・削除と、アーカイブとの同時実行に備えて、
    // レビューの行と処方版の行をロックしてから確かめる
    public Task<Review?> UpdateIfFragranceVersionVisibleAsync(long id, short rating, string comment);

    // 処方版が存在し、アーカイブされていなければ、レビューを削除する。削除できたら true
    // ロックは更新と同じ
    public Task<bool> DeleteIfFragranceVersionVisibleAsync(long id);
}
