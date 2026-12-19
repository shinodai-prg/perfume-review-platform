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

    // 処方版が存在し、アーカイブされていなければ、レビューを更新する
    public async Task<Review?> UpdateIfFragranceVersionVisibleAsync(long id, short rating, string comment)
    {
        // ロックの確認から更新までを、1つのトランザクションにまとめる
        await using var transaction = await _db.Database.BeginTransactionAsync();

        var review = await LockReviewIfFragranceVersionVisibleAsync(id);
        if (review == null)
        {
            return null;
        }

        // 変更の追跡の対象なので、値を書き換えて SaveChanges すれば UPDATE になる。
        // 更新日時は AppDbContext の SetTimestamps が設定する
        review.Rating = rating;
        review.Comment = comment;
        await _db.SaveChangesAsync();

        // コミットすると、更新が確定し、ロックが外れる
        await transaction.CommitAsync();
        return review;
    }

    // 処方版が存在し、アーカイブされていなければ、レビューを削除する
    public async Task<bool> DeleteIfFragranceVersionVisibleAsync(long id)
    {
        // ロックの確認から削除までを、1つのトランザクションにまとめる
        await using var transaction = await _db.Database.BeginTransactionAsync();

        var review = await LockReviewIfFragranceVersionVisibleAsync(id);
        if (review == null)
        {
            return false;
        }

        _db.Reviews.Remove(review);
        await _db.SaveChangesAsync();

        // コミットすると、削除が確定し、ロックが外れる
        await transaction.CommitAsync();
        return true;
    }

    // レビューの行と処方版の行をロックしてから読み、処方版が見えればレビューを返す。
    // レビューが存在しないか、処方版が見えなければ null。トランザクションの中で呼ぶこと
    private async Task<Review?> LockReviewIfFragranceVersionVisibleAsync(long id)
    {
        // レビューの行を FOR UPDATE でロックしてから読む。
        // 同じレビューへの更新・削除が先に始まっていれば、その確定を待ってから読む。
        // 読んだ後に書き換えるので、変更の追跡の対象にする（AsNoTracking を付けない）
        var reviews = await _db.Reviews
            .FromSql($"SELECT * FROM reviews WHERE id = {id} FOR UPDATE")
            .ToListAsync();

        if (reviews.Count == 0)
        {
            return null;
        }

        var review = reviews[0];

        // 処方版の行を FOR SHARE でロックしてから読む（投稿と同じ）
        var versions = await _db.FragranceVersions
            .FromSql($"SELECT * FROM fragrance_versions WHERE id = {review.FragranceVersionId} FOR SHARE")
            .AsNoTracking()
            .ToListAsync();

        if (versions.Count == 0 || versions[0].IsArchived)
        {
            return null;
        }

        return review;
    }
}
