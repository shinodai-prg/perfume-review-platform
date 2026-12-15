using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PerfumeReview.Api.Domain;

namespace PerfumeReview.Api.Data.Configurations;

public class ReviewConfiguration : IEntityTypeConfiguration<Review>
{
    public void Configure(EntityTypeBuilder<Review> builder)
    {
        // CHECK 制約
        builder.ToTable(t =>
        {
            // 評価を1〜5に限る
            t.HasCheckConstraint(
                "ck_reviews_rating",
                "rating BETWEEN 1 AND 5");

            // 本文は、空白以外の文字を1つ以上含む（空文字・空白だけの本文を拒否する）
            t.HasCheckConstraint(
                "ck_reviews_comment_not_blank",
                @"comment ~ '\S'");

            // 投稿者名は、空白以外の文字を1つ以上含む
            t.HasCheckConstraint(
                "ck_reviews_reviewer_name_not_blank",
                @"reviewer_name ~ '\S'");
        });

        // 外部キーと削除時の動作
        builder.HasOne(x => x.FragranceVersion)         // レビューは、処方版を1つ持つ
            .WithMany()                                 // 処方版側には、レビューの一覧を持たせない
            .HasForeignKey(x => x.FragranceVersionId)
            .OnDelete(DeleteBehavior.Restrict);         // レビューがある処方版は削除できない
    }
}
