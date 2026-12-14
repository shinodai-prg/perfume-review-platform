using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PerfumeReview.Api.Domain;

namespace PerfumeReview.Api.Data.Configurations;

public class FragranceVersionConfiguration : IEntityTypeConfiguration<FragranceVersion>
{
    public void Configure(EntityTypeBuilder<FragranceVersion> builder)
    {
        // CHECK 制約
        builder.ToTable(t =>
        {
            // 最初の処方は、直前の版も処方変更年も持たない
            t.HasCheckConstraint(
                "ck_fragrance_versions_initial_has_no_previous",
                "NOT (is_initial IS TRUE AND (previous_version_id IS NOT NULL OR reformulation_year IS NOT NULL))");

            // 版自身を直前の版に指定しない
            t.HasCheckConstraint(
                "ck_fragrance_versions_not_self_previous",
                "previous_version_id IS DISTINCT FROM id");

            // 処方変更年がある版は、最初の処方ではない（is_initial は false）
            t.HasCheckConstraint(
                "ck_fragrance_versions_year_means_not_initial",
                "reformulation_year IS NULL OR is_initial IS FALSE");
        });

        // 外部キーと削除時の動作
        builder.HasOne(x => x.FragranceConcentration)       // 処方版は、濃度の管理単位を1つ持つ
            .WithMany()                                     // 管理単位側には、処方版の一覧を持たせない
            .HasForeignKey(x => x.FragranceConcentrationId)
            .OnDelete(DeleteBehavior.Restrict);             // 処方版が残っている管理単位は削除できない

        // 直前の版は、同じ濃度の管理単位に属する版に限る（複合外部キー）
        // 複合外部キーの参照先にするため、(id, fragrance_concentration_id) の組を一意にする
        // キーにした列は、保存後に EF Core から変更できなくなる（処方版を別の管理単位へ移すことは想定しない）
        builder.HasAlternateKey(x => new { x.Id, x.FragranceConcentrationId });

        // (直前の版, 自分の管理単位) が、(id, 管理単位) の組として存在することを確かめる
        // previous_version_id が NULL の行は、PostgreSQL が検査しない（直前の版が不明・未登録）
        builder.HasOne<FragranceVersion>()                  // 処方版は、直前の版を1つ持つ（ナビゲーションは持たせない）
            .WithMany()                                     // 直前の版の側には、後続版の一覧を持たせない
            .HasForeignKey(x => new { x.PreviousVersionId, x.FragranceConcentrationId })
            .HasPrincipalKey(x => new { x.Id, x.FragranceConcentrationId })
            // 後続版から参照されている版は削除できない（DB では PostgreSQL の既定の NO ACTION）
            // NoAction だと、EF Core は追跡中の後続版の previous_version_id を先に NULL にしてから削除するため、
            // 参照されている版も削除できてしまう。ClientNoAction は後続版を変更せず、判定を DB の外部キーに任せる
            .OnDelete(DeleteBehavior.ClientNoAction);
    }
}
