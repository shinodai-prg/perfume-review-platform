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
}
