using Microsoft.EntityFrameworkCore;

namespace PerfumeReview.Api.Data;
// C#12以降では、プライマリコンストラクターを使って１行で書くことも出来る。
// public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options);

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }
}
