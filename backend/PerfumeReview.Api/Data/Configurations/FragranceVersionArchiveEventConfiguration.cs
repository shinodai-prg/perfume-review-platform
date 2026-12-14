using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PerfumeReview.Api.Domain;

namespace PerfumeReview.Api.Data.Configurations;

public class FragranceVersionArchiveEventConfiguration : IEntityTypeConfiguration<FragranceVersionArchiveEvent>
{
    public void Configure(EntityTypeBuilder<FragranceVersionArchiveEvent> builder)
    {
        // enum を、メンバー名の文字列（'Archived' など）で保存する
        builder.Property(x => x.Action).HasConversion<string>();

        // 操作日時は、DB が INSERT 時に入れる（アプリが値を入れなかった場合）
        builder.Property(x => x.OccurredAt).HasDefaultValueSql("now()");

        // CHECK 制約
        builder.ToTable(t =>
        {
            // 操作の種類を2つに限る（ArchiveAction enum のメンバー名と一致させる）
            t.HasCheckConstraint(
                "ck_fragrance_version_archive_events_action",
                "action IN ('Archived', 'Unarchived')");
        });

        // 外部キーと削除時の動作
        builder.HasOne(x => x.FragranceVersion)         // 履歴は、処方版を1つ持つ
            .WithMany()                                 // 処方版側には、履歴の一覧を持たせない
            .HasForeignKey(x => x.FragranceVersionId)
            .OnDelete(DeleteBehavior.Cascade);          // 処方版を削除したら、履歴も削除
    }
}
