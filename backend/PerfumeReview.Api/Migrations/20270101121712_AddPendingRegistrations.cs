using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace PerfumeReview.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddPendingRegistrations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "pending_registrations",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    email = table.Column<string>(type: "text", nullable: false),
                    code_hash = table.Column<byte[]>(type: "bytea", nullable: false),
                    attempt_count = table.Column<int>(type: "integer", nullable: false),
                    expires_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_pending_registrations", x => x.id);
                    table.CheckConstraint("ck_pending_registrations_attempt_count_not_negative", "attempt_count >= 0");
                    table.CheckConstraint("ck_pending_registrations_code_hash_length", "octet_length(code_hash) = 32");
                });

            // 1つのメールアドレスに1行だけにする（大文字小文字の違いだけなら同じとみなす。ADR0008）。
            // 新しく登録が来たら、この一意インデックスに当たった行を上書きする（INSERT ... ON CONFLICT (lower(email))）。
            // 式インデックスは EF Core のモデルで表せないので、生 SQL で作る（users と同じ）
            migrationBuilder.Sql("""
                CREATE UNIQUE INDEX ux_pending_registrations_email_normalized
                    ON pending_registrations (lower(email));
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX IF EXISTS ux_pending_registrations_email_normalized;");

            migrationBuilder.DropTable(
                name: "pending_registrations");
        }
    }
}
