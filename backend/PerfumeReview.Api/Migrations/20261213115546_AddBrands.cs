using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace PerfumeReview.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddBrands : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "brands",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    name = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_brands", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "brand_previous_names",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    brand_id = table.Column<long>(type: "bigint", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    used_from_year = table.Column<int>(type: "integer", nullable: true),
                    used_until_year = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_brand_previous_names", x => x.id);
                    table.CheckConstraint("ck_brand_previous_names_used_years", "used_from_year IS NULL OR used_until_year IS NULL OR used_from_year <= used_until_year");
                    table.ForeignKey(
                        name: "fk_brand_previous_names_brands_brand_id",
                        column: x => x.brand_id,
                        principalTable: "brands",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_brand_previous_names_brand_id",
                table: "brand_previous_names",
                column: "brand_id");

            migrationBuilder.Sql("""
                CREATE UNIQUE INDEX ux_brands_name_normalized
                    ON brands (lower(btrim(regexp_replace(name, '\s+', ' ', 'g'))));
                """);

            migrationBuilder.Sql("""
                CREATE UNIQUE INDEX ux_brand_previous_names_name_period
                    ON brand_previous_names (brand_id, lower(btrim(regexp_replace(name, '\s+', ' ', 'g'))), used_from_year, used_until_year)
                    NULLS NOT DISTINCT;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX IF EXISTS ux_brands_name_normalized;");
            migrationBuilder.Sql("DROP INDEX IF EXISTS ux_brand_previous_names_name_period;");

            migrationBuilder.DropTable(
                name: "brand_previous_names");

            migrationBuilder.DropTable(
                name: "brands");
        }
    }
}
