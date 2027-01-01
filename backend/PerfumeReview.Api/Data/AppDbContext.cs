using Microsoft.EntityFrameworkCore;
using PerfumeReview.Api.Domain;

namespace PerfumeReview.Api.Data;
// C#12以降では、プライマリコンストラクターを使って１行で書くことも出来る。
// public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options);

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }

    public DbSet<Brand> Brands => Set<Brand>();
    public DbSet<BrandPreviousName> BrandPreviousNames => Set<BrandPreviousName>();
    public DbSet<Fragrance> Fragrances => Set<Fragrance>();
    public DbSet<FragranceConcentration> FragranceConcentrations => Set<FragranceConcentration>();
    public DbSet<FragranceVersion> FragranceVersions => Set<FragranceVersion>();
    public DbSet<FragranceVersionArchiveEvent> FragranceVersionArchiveEvents => Set<FragranceVersionArchiveEvent>();
    public DbSet<Review> Reviews => Set<Review>();
    public DbSet<User> Users => Set<User>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<PendingRegistration> PendingRegistrations => Set<PendingRegistration>();

    // 同期版・非同期版のどちらで保存しても、保存の直前に作成日時・更新日時を設定する。
    // 引数なしの SaveChanges() / SaveChangesAsync(CancellationToken) は、内部でこの2つを呼ぶ
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        SetTimestamps();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        SetTimestamps();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    // 変更の追跡（ChangeTracker）から、IHasTimestamps を実装したエンティティを探して時刻を設定する
    private void SetTimestamps()
    {
        // Npgsql は timestamptz に UTC の DateTime しか保存できないため、UtcNow を使う
        var now = DateTime.UtcNow;

        foreach (var entry in ChangeTracker.Entries<IHasTimestamps>())
        {
            switch (entry.State)
            {
                case EntityState.Added:
                    entry.Entity.CreatedAt = now;
                    entry.Entity.UpdatedAt = now;
                    break;

                case EntityState.Modified:
                    entry.Entity.UpdatedAt = now;
                    // 作成日時は、更新時に書き換えられないようにする
                    entry.Property(x => x.CreatedAt).IsModified = false;
                    break;
            }
        }
    }
}
