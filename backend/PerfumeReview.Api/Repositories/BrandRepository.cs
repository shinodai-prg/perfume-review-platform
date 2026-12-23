using Microsoft.EntityFrameworkCore;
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

    // ブランドを追加する
    public async Task AddAsync(Brand brand)
    {
        _db.Brands.Add(brand);
        await _db.SaveChangesAsync();
    }
}
