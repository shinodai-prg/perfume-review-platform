using Microsoft.EntityFrameworkCore;
using Npgsql;
using PerfumeReview.Api.Data;
using PerfumeReview.Api.Domain;

namespace PerfumeReview.Api.Repositories;

// IBrandRepository の実装。EF Core（AppDbContext）を知っているのは、このクラスだけ
public class BrandRepository : IBrandRepository
{
    private readonly AppDbContext _db;

    public BrandRepository(AppDbContext db) => _db = db;

    // ID でブランドを1件取得する。見つからなければ null
    public Task<Brand?> FindByIdAsync(long id)
        => _db.Brands.FirstOrDefaultAsync(b => b.Id == id);

    // 同じ名前のブランドが無ければ、ブランドを追加する
    public async Task<bool> AddIfNameNotDuplicatedAsync(Brand brand)
    {
        _db.Brands.Add(brand);

        try
        {
            await _db.SaveChangesAsync();
            return true;
        }
        // 名前の一意インデックスに当たったときだけ捕まえる。
        // when の条件に合わない例外（ほかの制約の違反、DB に接続できないなど）は、捕まえずにそのまま投げる（500になる）
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: NameUniqueIndex,
        })
        {
            // 追加に失敗した brand は、まだ「追加する予定」として AppDbContext に残っている。
            // 同じリクエストで後から SaveChangesAsync を呼んだときに、もう一度追加しようとしないように外す
            _db.Entry(brand).State = EntityState.Detached;
            return false;
        }
    }

    // 名前の重複を防ぐ一意インデックス（migration AddBrands で生 SQL で作った式インデックス）
    private const string NameUniqueIndex = "ux_brands_name_normalized";
}
