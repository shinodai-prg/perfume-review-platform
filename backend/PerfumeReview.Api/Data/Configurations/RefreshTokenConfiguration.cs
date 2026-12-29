using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PerfumeReview.Api.Domain;

namespace PerfumeReview.Api.Data.Configurations;

public class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        // CHECK 制約
        builder.ToTable(t =>
        {
            // SHA-256 は32バイト
            t.HasCheckConstraint(
                "ck_refresh_tokens_token_hash_length",
                "octet_length(token_hash) = 32");

            // このトークンの有効期限は、系列の有効期限を超えない
            t.HasCheckConstraint(
                "ck_refresh_tokens_expires_at_within_family",
                "expires_at <= family_expires_at");
        });

        // 届いたトークンのハッシュで探すための一意インデックス
        builder.HasIndex(x => x.TokenHash)
            .IsUnique()
            .HasDatabaseName("ux_refresh_tokens_token_hash");

        // 使い回しを検知したときに、同じ系列をまとめて止めるためのインデックス（PR2で使う）
        builder.HasIndex(x => x.FamilyId)
            .HasDatabaseName("ix_refresh_tokens_family_id");

        // 外部キーと削除時の動作
        builder.HasOne<User>()                          // Refresh Token は、ユーザーを1人持つ
            .WithMany()                                 // ユーザー側には、Refresh Token の一覧を持たせない
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);          // ユーザーを削除したら、その Refresh Token も削除する
    }
}
