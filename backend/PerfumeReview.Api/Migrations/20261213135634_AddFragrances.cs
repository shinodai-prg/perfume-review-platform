using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace PerfumeReview.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddFragrances : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "fragrances",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    brand_id = table.Column<long>(type: "bigint", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    release_year = table.Column<int>(type: "integer", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_fragrances", x => x.id);
                    table.ForeignKey(
                        name: "fk_fragrances_brands_brand_id",
                        column: x => x.brand_id,
                        principalTable: "brands",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "fragrance_concentrations",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    fragrance_id = table.Column<long>(type: "bigint", nullable: false),
                    concentration = table.Column<string>(type: "text", nullable: false),
                    other_concentration_name = table.Column<string>(type: "text", nullable: true),
                    is_discontinued = table.Column<bool>(type: "boolean", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_fragrance_concentrations", x => x.id);
                    table.CheckConstraint("ck_fragrance_concentrations_concentration", "concentration IN ('Parfum', 'ExtraitDeParfum', 'EDP', 'EDT', 'EDC', 'Other', 'Unknown')");
                    table.CheckConstraint("ck_fragrance_concentrations_other_name", "(concentration = 'Other') = (other_concentration_name IS NOT NULL)");
                    table.ForeignKey(
                        name: "fk_fragrance_concentrations_fragrances_fragrance_id",
                        column: x => x.fragrance_id,
                        principalTable: "fragrances",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_fragrance_concentrations_fragrance_id",
                table: "fragrance_concentrations",
                column: "fragrance_id");

            migrationBuilder.CreateIndex(
                name: "ix_fragrances_brand_id",
                table: "fragrances",
                column: "brand_id");

            // 以下は EF Core の HasIndex で表現できないため、生 SQL で作る（ADR 0002）

            // 同じブランドの同名の香水は 1 件（大文字小文字・前後と連続した空白を無視）
            migrationBuilder.Sql("""
                CREATE UNIQUE INDEX ux_fragrances_brand_name_normalized
                    ON fragrances (
                        brand_id,
                        lower(btrim(regexp_replace(name, '\s+', ' ', 'g'))));
                """);

            // 同じ香水に、同じ濃度の管理単位は 1 つ（Other と Unknown は対象外の部分インデックス）
            migrationBuilder.Sql("""
                CREATE UNIQUE INDEX ux_fragrance_concentrations_fragrance_concentration
                    ON fragrance_concentrations (fragrance_id, concentration)
                    WHERE concentration NOT IN ('Other', 'Unknown');
                """);

            // 同じ香水に、具体的な濃度名が同じ Other は 1 つ（大文字小文字・前後と連続した空白を無視）
            migrationBuilder.Sql("""
                CREATE UNIQUE INDEX ux_fragrance_concentrations_other_name
                    ON fragrance_concentrations (
                        fragrance_id,
                        lower(btrim(regexp_replace(other_concentration_name, '\s+', ' ', 'g'))))
                    WHERE concentration = 'Other';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX IF EXISTS ux_fragrance_concentrations_other_name;");
            migrationBuilder.Sql("DROP INDEX IF EXISTS ux_fragrance_concentrations_fragrance_concentration;");
            migrationBuilder.Sql("DROP INDEX IF EXISTS ux_fragrances_brand_name_normalized;");

            migrationBuilder.DropTable(
                name: "fragrance_concentrations");

            migrationBuilder.DropTable(
                name: "fragrances");
        }
    }
}
