using Microsoft.EntityFrameworkCore;
using PerfumeReview.Api.Data;
using PerfumeReview.Api.Domain;

namespace PerfumeReview.Api.Repositories;

// IReviewRepository の実装。EF Core（AppDbContext）を知っているのは、このクラスだけ
public class ReviewRepository : IReviewRepository
{
    // DI で渡された AppDbContext を、このクラスの中で使えるように持っておく
    private readonly AppDbContext _db;

    public ReviewRepository(AppDbContext db) => _db = db;

    // ID でレビューを1件取得する。見つからなければ null
    public Task<Review?> FindByIdAsync(long id)
        => _db.Reviews.FirstOrDefaultAsync(r => r.Id == id);

    // 処方版のレビューを新着順で取得する
    public Task<List<Review>> ListByFragranceVersionIdAsync(long fragranceVersionId)
        => _db.Reviews
            .Where(r => r.FragranceVersionId == fragranceVersionId)
            .OrderByDescending(r => r.CreatedAt)
            .ThenByDescending(r => r.Id)
            .ToListAsync();

    // 処方版が存在し、アーカイブされていないか
    public Task<bool> IsFragranceVersionVisibleAsync(long fragranceVersionId)
        => _db.FragranceVersions
            .AnyAsync(v => v.Id == fragranceVersionId && !v.IsArchived);

    // 処方版が存在し、アーカイブされていなければ、レビューを追加する
    public async Task<bool> AddIfFragranceVersionVisibleAsync(Review review)
    {
        // ロックの確認から追加までを、1つのトランザクションにまとめる
        await using var transaction = await _db.Database.BeginTransactionAsync();

        // 処方版の行を FOR SHARE でロックしてから読む。
        // アーカイブ（行の更新）はこのロックが外れるまで待たされ、
        // 先にアーカイブが始まっていれば、こちらがその確定を待ってから読む
        var versions = await _db.FragranceVersions
            .FromSql($"SELECT * FROM fragrance_versions WHERE id = {review.FragranceVersionId} FOR SHARE")
            .AsNoTracking()
            .ToListAsync();

        // 存在しない、またはアーカイブ済みなら追加しない。
        // コミットせずにメソッドを抜けると、トランザクションはロールバックされる
        if (versions.Count == 0 || versions[0].IsArchived)
        {
            return false;
        }

        _db.Reviews.Add(review);
        await _db.SaveChangesAsync();

        // コミットすると、追加が確定し、ロックが外れる
        await transaction.CommitAsync();
        return true;
    }
}
