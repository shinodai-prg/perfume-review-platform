using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PerfumeReview.Api.Domain;

namespace PerfumeReview.Api.Data.Configurations;

public class FragranceConcentrationConfiguration : IEntityTypeConfiguration<FragranceConcentration>
{
    public void Configure(EntityTypeBuilder<FragranceConcentration> builder)
    {
        // enum を、メンバー名の文字列（'EDP' など）で保存する
        builder.Property(x => x.Concentration).HasConversion<string>();

        // CHECK 制約
        builder.ToTable(t =>
        {
            // 濃度の値を 7 つに限る（Concentration enum のメンバー名と一致させる）
            t.HasCheckConstraint(
                "ck_fragrance_concentrations_concentration",
                "concentration IN ('Parfum', 'ExtraitDeParfum', 'EDP', 'EDT', 'EDC', 'Other', 'Unknown')");

            // Other のときだけ、具体的な濃度名を持つ（Other なら必須、それ以外は NULL）
            t.HasCheckConstraint(
                "ck_fragrance_concentrations_other_name",
                "(concentration = 'Other') = (other_concentration_name IS NOT NULL)");
        });

        // 外部キーと削除時の動作
        builder.HasOne(x => x.Fragrance)            // 濃度は、香水を1つ持つ
            .WithMany(b => b.Concentrations)        // 香水は、濃度を複数持つ
            .HasForeignKey(x => x.FragranceId)      // つなぐ値は FragranceId
            .OnDelete(DeleteBehavior.Cascade);      // 香水削除時の動作はCascade
    }
}
