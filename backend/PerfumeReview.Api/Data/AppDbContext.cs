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
}
