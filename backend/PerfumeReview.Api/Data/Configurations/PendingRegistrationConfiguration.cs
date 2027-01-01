using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PerfumeReview.Api.Domain;

namespace PerfumeReview.Api.Data.Configurations;

public class PendingRegistrationConfiguration : IEntityTypeConfiguration<PendingRegistration>
{
    public void Configure(EntityTypeBuilder<PendingRegistration> builder)
    {
        // CHECK 制約
        builder.ToTable(t =>
        {
            // HMAC-SHA256 は32バイト
            t.HasCheckConstraint(
                "ck_pending_registrations_code_hash_length",
                "octet_length(code_hash) = 32");

            // 試した回数は0以上
            t.HasCheckConstraint(
                "ck_pending_registrations_attempt_count_not_negative",
                "attempt_count >= 0");
        });

        // メールアドレスの一意インデックス（lower(email) の式インデックス）は、
        // EF Core のモデルでは表せないので、migration AddPendingRegistrations に生 SQL で書いている（users と同じ）
    }
}
