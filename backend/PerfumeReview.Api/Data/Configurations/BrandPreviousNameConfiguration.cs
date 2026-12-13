using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PerfumeReview.Api.Domain;

namespace PerfumeReview.Api.Data.Configurations;

public class BrandPreviousNameConfiguration : IEntityTypeConfiguration<BrandPreviousName>
{
    public void Configure(EntityTypeBuilder<BrandPreviousName> builder)
    {
        // CHECK 制約
        builder.ToTable(t => t.HasCheckConstraint(
            "ck_brand_previous_names_used_years",
            "used_from_year IS NULL OR used_until_year IS NULL OR used_from_year <= used_until_year"));

        // 外部キーと削除時の動作
        builder.HasOne(x => x.Brand)            // 旧名称は、ブランドを1つ持つ
            .WithMany(b => b.PreviousNames)     // ブランドは、旧名称を複数持つ
            .HasForeignKey(x => x.BrandId)      // つなぐ値は BrandId
            .OnDelete(DeleteBehavior.Cascade);  // ブランド削除時の動作はCascade
    }
}
