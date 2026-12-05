using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aero.Tenant.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261205111048_TimezoneCatalog : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Timezone",
            columns: table => new
            {
                Code = table.Column<string>(type: "citext", maxLength: 50, nullable: false),
                Description = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Timezone", x => x.Code);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Timezone");
    }
}
