using Microsoft.EntityFrameworkCore;
using Npgsql;
using PerfumeReview.Api.Data;
using PerfumeReview.Api.Domain;

namespace PerfumeReview.Api.Repositories;

// IUserRepository の実装。EF Core（AppDbContext）を知っているのは、このクラスだけ
public class UserRepository : IUserRepository
{
    private readonly AppDbContext _db;

    public UserRepository(AppDbContext db) => _db = db;

    // 同じメールアドレスのユーザーがいなければ、ユーザーを追加する
    public async Task<bool> AddIfEmailNotDuplicatedAsync(User user)
    {
        _db.Users.Add(user);

        try
        {
            await _db.SaveChangesAsync();
            return true;
        }
        // EF Core は DB のエラー（PostgresException）を DbUpdateException に包んで投げるので、外側の型で受けて中身を見る。
        // メールアドレスの一意インデックスに当たったときだけ捕まえ、それ以外（ほかの制約の違反、DB に接続できないなど）は
        // 捕まえずにそのまま投げる（500になる）
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: EmailUniqueIndex,
        })
        {
            // 追加に失敗した user は、まだ「追加する予定」として AppDbContext に残っている。
            // 同じリクエストで後から SaveChangesAsync を呼んだときに、もう一度追加しようとしないように外す
            _db.Entry(user).State = EntityState.Detached;
            return false;
        }
    }

    // ID でユーザーを1件取得する。見つからなければ null
    public Task<User?> FindByIdAsync(long id)
        => _db.Users.FirstOrDefaultAsync(u => u.Id == id);

    // メールアドレスでユーザーを1件取得する。見つからなければ null。
    // ToLower() は SQL の lower() に変換されるので、一意インデックス（lower(email)）と同じ比べ方になり、インデックスも使われる。
    // IDE は string.Equals(..., StringComparison.OrdinalIgnoreCase) を勧める（CA1862）が、EF Core はそれを SQL に変換できないので使わない
    public Task<User?> FindByEmailAsync(string email)
        => _db.Users.FirstOrDefaultAsync(u => u.Email.ToLower() == email.ToLower());

    // パスワードのハッシュを新しい値に置き換えて保存する
    public async Task UpdatePasswordHashAsync(User user, string passwordHash)
    {
        user.PasswordHash = passwordHash;
        await _db.SaveChangesAsync();
    }

    // メールアドレスの重複を防ぐ一意インデックス（migration AddUsers で生 SQL で作った式インデックス）
    private const string EmailUniqueIndex = "ux_users_email_normalized";
}
