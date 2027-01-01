using Microsoft.EntityFrameworkCore;
using PerfumeReview.Api.Data;
using PerfumeReview.Api.Domain;

namespace PerfumeReview.Api.Repositories;

// IUserRepository の実装。EF Core（AppDbContext）を知っているのは、このクラスだけ
public class UserRepository : IUserRepository
{
    private readonly AppDbContext _db;

    public UserRepository(AppDbContext db) => _db = db;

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
}
