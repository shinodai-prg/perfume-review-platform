using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PerfumeReview.Api.Domain;

namespace PerfumeReview.Api.Data.Configurations;

public class FragranceConfiguration : IEntityTypeConfiguration<Fragrance>
{
    public void Configure(EntityTypeBuilder<Fragrance> builder)
    {
        // 外部キーと削除時の動作
        builder.HasOne(x => x.Brand)            // 香水は、ブランドを1つ持つ
            .WithMany(b => b.Fragrances)        // ブランドは、香水を複数持つ
            .HasForeignKey(x => x.BrandId)      // つなぐ値は BrandId
            .OnDelete(DeleteBehavior.Restrict); // 香水があるブランドは削除できない
    }
}
