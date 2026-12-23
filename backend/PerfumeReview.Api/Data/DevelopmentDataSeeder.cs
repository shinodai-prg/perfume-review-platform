using Microsoft.EntityFrameworkCore;
using PerfumeReview.Api.Domain;

namespace PerfumeReview.Api.Data;

// 開発環境で、レビューを試せるだけの最小限のマスタデータを入れる。
// マスタデータを登録する API がまだ無いため、clone してすぐ Swagger から投稿を試せるようにする。
// EF Core の UseSeeding / UseAsyncSeeding から、マイグレーションの適用後に呼ばれる
public static class DevelopmentDataSeeder
{
    // Migrate() / EnsureCreated() など、同期版から呼ばれる
    public static void Seed(DbContext context)
    {
        // ブランドが1件でもあれば、もう入れたものとして何もしない（起動のたびに呼ばれるため）
        if (context.Set<Brand>().Any())
        {
            return;
        }

        AddSampleData(context);
        context.SaveChanges();
    }

    // MigrateAsync() / EnsureCreatedAsync() など、非同期版から呼ばれる
    public static async Task SeedAsync(DbContext context, CancellationToken cancellationToken)
    {
        if (await context.Set<Brand>().AnyAsync(cancellationToken))
        {
            return;
        }

        AddSampleData(context);
        await context.SaveChangesAsync(cancellationToken);
    }

    // ブランド → 香水 → 濃度 → 処方版を、ナビゲーションでつないで追加する。
    // ID は DB が振るので、新しい DB なら処方版のIDは EDP が1、EDT が2 になる
    private static void AddSampleData(DbContext context)
    {
        var edp = new FragranceConcentration { Concentration = Concentration.EDP, IsDiscontinued = false };
        var edt = new FragranceConcentration { Concentration = Concentration.EDT, IsDiscontinued = false };

        var brand = new Brand
        {
            Name = "サンプルブランド",
            Fragrances =
            [
                new Fragrance
                {
                    Name = "サンプルの香水",
                    ReleaseYear = 2010,
                    Concentrations = [edp, edt],
                },
            ],
        };

        // 濃度には処方版の一覧のナビゲーションが無いので、処方版の側から濃度を指して追加する
        context.Add(brand);
        context.AddRange(
            new FragranceVersion { FragranceConcentration = edp, IsInitial = true },
            new FragranceVersion { FragranceConcentration = edt, IsInitial = true });
    }
}
