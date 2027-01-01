using Microsoft.EntityFrameworkCore;
using Npgsql;
using PerfumeReview.Api.Data;
using PerfumeReview.Api.Domain;

namespace PerfumeReview.Api.Repositories;

// IPendingRegistrationRepository の実装。EF Core（AppDbContext）を知っているのは、このクラスだけ
public class PendingRegistrationRepository : IPendingRegistrationRepository
{
    private readonly AppDbContext _db;

    public PendingRegistrationRepository(AppDbContext db) => _db = db;

    // 同じメールアドレスの行があれば上書きし、なければ作る。
    // EF Core には upsert が無いので、PostgreSQL の INSERT ... ON CONFLICT を SQL で書く。
    // 「探してから、あれば UPDATE・なければ INSERT」と2回に分けると、同時に来た2つがどちらも「ない」と判断して
    // 2行できてしまう（一意インデックスがあるので片方は例外になる）。1文にすれば、DB が1行にそろえる。
    // $"..." の中の {値} は、文字列に埋め込まれるのではなく SQL のパラメーターとして渡される（SQL インジェクションにならない）
    public async Task UpsertAsync(PendingRegistration registration)
    {
        await _db.Database.ExecuteSqlAsync($"""
            INSERT INTO pending_registrations (email, code_hash, attempt_count, expires_at, created_at)
            VALUES ({registration.Email}, {registration.CodeHash}, 0, {registration.ExpiresAt}, {registration.CreatedAt})
            ON CONFLICT (lower(email)) DO UPDATE SET
                email = EXCLUDED.email,
                code_hash = EXCLUDED.code_hash,
                attempt_count = 0,
                expires_at = EXCLUDED.expires_at,
                created_at = EXCLUDED.created_at
            """);
    }

    // メールアドレスで1件取得する。見つからなければ null。
    // 書き換えは UPDATE / DELETE 文で直接行うので、変更の追跡はしない（RefreshTokenRepository と同じ）
    public Task<PendingRegistration?> FindByEmailAsync(string email)
        => _db.PendingRegistrations
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Email.ToLower() == email.ToLower());

    // 試した回数を1増やす（UPDATE ... SET attempt_count = attempt_count + 1 WHERE ... AND attempt_count < 上限）。
    // 「読んだ回数が上限未満なら、比べてから増やす」だと、同時にたくさん送られたときに全部が「まだ上限未満」と読んで、
    // 上限を超えて試せてしまう。1本の UPDATE で数えれば、上限を超えた分は0行になる（RotateAsync と同じ考え方）
    public async Task<bool> TryUseAttemptAsync(PendingRegistration registration, int maxAttempts)
    {
        var updatedRows = await _db.PendingRegistrations
            .Where(p => p.Id == registration.Id
                && p.CodeHash == registration.CodeHash
                && p.AttemptCount < maxAttempts)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.AttemptCount, p => p.AttemptCount + 1));

        return updatedRows == 1;
    }

    // 確認前の行を消して、user を追加する
    public async Task<bool> CompleteAsync(PendingRegistration registration, User user)
    {
        // 「確認前の行を消す」と「ユーザーの追加」を1つのトランザクションにまとめる。
        // 片方だけ確定すると、同じコードでもう一度確認できたり、登録が消えたのにユーザーがいなかったりするため
        await using var transaction = await _db.Database.BeginTransactionAsync();

        // 読んだときと同じコードの行だけを消す（DELETE ... WHERE id = @id AND code_hash = @hash）。
        // 同じコードで同時に2回確認されても、先に DELETE した方だけが1行を消し、後の方は0行になる。
        // 間に新しい登録で上書きされていた（古いコードになった）ときも0行になる
        var deletedRows = await _db.PendingRegistrations
            .Where(p => p.Id == registration.Id && p.CodeHash == registration.CodeHash)
            .ExecuteDeleteAsync();

        // 0行なら、コミットせずにメソッドを抜ける（トランザクションはロールバックされる）
        if (deletedRows == 0)
        {
            return false;
        }

        _db.Users.Add(user);

        try
        {
            await _db.SaveChangesAsync();
        }
        // 同じメールアドレスのユーザーがすでにいた。登録済みのメールアドレスでは確認前の行を作らないが、
        // 「登録済みか確かめる」と「行を作る」の間に、同じメールアドレスの確認が済んだときだけ起こりうる。
        // EF Core は DB のエラー（PostgresException）を DbUpdateException に包んで投げるので、外側の型で受けて中身を見る
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: UserEmailUniqueIndex,
        })
        {
            // 追加に失敗した user は、まだ「追加する予定」として AppDbContext に残っているので外す
            _db.Entry(user).State = EntityState.Detached;
            return false;
        }

        await transaction.CommitAsync();
        return true;
    }

    // users のメールアドレスの重複を防ぐ一意インデックス（migration AddUsers で生 SQL で作った式インデックス）
    private const string UserEmailUniqueIndex = "ux_users_email_normalized";
}
