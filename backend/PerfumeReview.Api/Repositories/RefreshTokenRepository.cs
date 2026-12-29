using Microsoft.EntityFrameworkCore;
using PerfumeReview.Api.Data;
using PerfumeReview.Api.Domain;

namespace PerfumeReview.Api.Repositories;

// IRefreshTokenRepository の実装。EF Core（AppDbContext）を知っているのは、このクラスだけ
public class RefreshTokenRepository : IRefreshTokenRepository
{
    private readonly AppDbContext _db;

    public RefreshTokenRepository(AppDbContext db) => _db = db;

    // Refresh Token を追加する
    public async Task AddAsync(RefreshToken token)
    {
        _db.RefreshTokens.Add(token);
        await _db.SaveChangesAsync();
    }

    // トークンのハッシュで1件取得する。見つからなければ null。
    // 書き換えは RotateAsync が UPDATE 文で直接行うので、変更の追跡はしない
    public Task<RefreshToken?> FindByHashAsync(byte[] tokenHash)
        => _db.RefreshTokens
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.TokenHash == tokenHash);

    // used を使えなくして、next を追加する
    public async Task<bool> RotateAsync(RefreshToken used, RefreshToken next, DateTime revokedAt)
    {
        // 「使えなくする」と「新しいトークンの追加」を1つのトランザクションにまとめる。
        // 片方だけ確定すると、古いトークンは止まったのに新しいトークンが無い、という状態になるため
        await using var transaction = await _db.Database.BeginTransactionAsync();

        // まだ使えるときだけ revoked_at を入れる（UPDATE ... WHERE id = @id AND revoked_at IS NULL）。
        // 同じトークンで同時に2回更新されても、先に UPDATE した方だけが1行を書き換え、後の方は0行になる。
        // 先に読んで「まだ使える」と確かめるだけだと、両方が確かめた後に両方が更新して、新しいトークンが2つできてしまう
        var revokedRows = await _db.RefreshTokens
            .Where(t => t.Id == used.Id && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, (DateTime?)revokedAt));

        // 0行なら、すでに使えなくなっていた。コミットせずにメソッドを抜けると、トランザクションはロールバックされる
        if (revokedRows == 0)
        {
            return false;
        }

        _db.RefreshTokens.Add(next);
        await _db.SaveChangesAsync();

        await transaction.CommitAsync();
        used.RevokedAt = revokedAt;
        return true;
    }

    // 系列のうち、まだ使える Refresh Token をすべて使えなくする。
    // すでに使えなくなっている行は、いつ使われたかの記録を残すために書き換えない。
    // UPDATE 文1本だけなので、トランザクションは要らない（1本の SQL は、全部変わるか何も変わらないかのどちらか）
    public async Task RevokeFamilyAsync(Guid familyId, DateTime revokedAt)
    {
        await _db.RefreshTokens
            .Where(t => t.FamilyId == familyId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, (DateTime?)revokedAt));
    }
}
