using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace PerfumeReview.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddFragranceVersions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "fragrance_versions",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    fragrance_concentration_id = table.Column<long>(type: "bigint", nullable: false),
                    is_initial = table.Column<bool>(type: "boolean", nullable: true),
                    reformulation_year = table.Column<int>(type: "integer", nullable: true),
                    description = table.Column<string>(type: "text", nullable: true),
                    previous_version_id = table.Column<long>(type: "bigint", nullable: true),
                    is_archived = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_fragrance_versions", x => x.id);
                    table.UniqueConstraint("ak_fragrance_versions_id_fragrance_concentration_id", x => new { x.id, x.fragrance_concentration_id });
                    table.CheckConstraint("ck_fragrance_versions_initial_has_no_previous", "NOT (is_initial IS TRUE AND (previous_version_id IS NOT NULL OR reformulation_year IS NOT NULL))");
                    table.CheckConstraint("ck_fragrance_versions_not_self_previous", "previous_version_id IS DISTINCT FROM id");
                    table.CheckConstraint("ck_fragrance_versions_year_means_not_initial", "reformulation_year IS NULL OR is_initial IS FALSE");
                    table.ForeignKey(
                        name: "fk_fragrance_versions_fragrance_concentrations_fragrance_conce",
                        column: x => x.fragrance_concentration_id,
                        principalTable: "fragrance_concentrations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_fragrance_versions_fragrance_versions_previous_version_id_f",
                        columns: x => new { x.previous_version_id, x.fragrance_concentration_id },
                        principalTable: "fragrance_versions",
                        principalColumns: new[] { "id", "fragrance_concentration_id" });
                });

            migrationBuilder.CreateTable(
                name: "fragrance_version_archive_events",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    fragrance_version_id = table.Column<long>(type: "bigint", nullable: false),
                    action = table.Column<string>(type: "text", nullable: false),
                    reason = table.Column<string>(type: "text", nullable: true),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_fragrance_version_archive_events", x => x.id);
                    table.CheckConstraint("ck_fragrance_version_archive_events_action", "action IN ('Archived', 'Unarchived')");
                    table.ForeignKey(
                        name: "fk_fragrance_version_archive_events_fragrance_versions_fragran",
                        column: x => x.fragrance_version_id,
                        principalTable: "fragrance_versions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_fragrance_version_archive_events_fragrance_version_id",
                table: "fragrance_version_archive_events",
                column: "fragrance_version_id");

            migrationBuilder.CreateIndex(
                name: "ix_fragrance_versions_fragrance_concentration_id",
                table: "fragrance_versions",
                column: "fragrance_concentration_id");

            migrationBuilder.CreateIndex(
                name: "ix_fragrance_versions_previous_version_id_fragrance_concentrat",
                table: "fragrance_versions",
                columns: new[] { "previous_version_id", "fragrance_concentration_id" });

            // 以下は生 SQL で作る（ADR 0002）
            // HasIndex(...).HasFilter(...) で書くと、EF Core が同じ列の FK 用インデックスを省き、
            // 名前も snake_case の規約で付け直されるため、意図どおりに作れない

            // 最初の処方は、同じ濃度の管理単位につき 1 件まで（is_initial が true の行だけを対象にした部分インデックス）
            migrationBuilder.Sql("""
                CREATE UNIQUE INDEX ux_fragrance_versions_initial
                    ON fragrance_versions (fragrance_concentration_id)
                    WHERE is_initial;
                """);

            // 同じ条件の版どうしで、補足が重複しない（大文字小文字・前後と連続した空白を無視）
            // is_initial と reformulation_year の NULL（不明）どうしも同じ条件として比べる（NULLS NOT DISTINCT、PostgreSQL 15 以降）
            // 補足のない版は対象外
            migrationBuilder.Sql("""
                CREATE UNIQUE INDEX ux_fragrance_versions_description_normalized
                    ON fragrance_versions (
                        fragrance_concentration_id,
                        is_initial,
                        reformulation_year,
                        lower(btrim(regexp_replace(description, '\s+', ' ', 'g'))))
                    NULLS NOT DISTINCT
                    WHERE description IS NOT NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX IF EXISTS ux_fragrance_versions_description_normalized;");
            migrationBuilder.Sql("DROP INDEX IF EXISTS ux_fragrance_versions_initial;");

            migrationBuilder.DropTable(
                name: "fragrance_version_archive_events");

            migrationBuilder.DropTable(
                name: "fragrance_versions");
        }
    }
}
