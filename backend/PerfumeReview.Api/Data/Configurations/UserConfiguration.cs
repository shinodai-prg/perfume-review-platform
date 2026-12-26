using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PerfumeReview.Api.Domain;

namespace PerfumeReview.Api.Data.Configurations;

public class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        // CHECK 制約
        builder.ToTable(t =>
        {
            // 表示名は、空白以外の文字を1つ以上含む（空文字・空白だけの名前を拒否する）
            t.HasCheckConstraint(
                "ck_users_display_name_not_blank",
                @"display_name ~ '\S'");
        });

        // メールアドレスの一意インデックス（lower(email) の式インデックス）は、
        // EF Core のモデルでは表せないので、migration AddUsers に生 SQL で書いている
    }
}
