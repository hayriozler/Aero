using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aero.Flight.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261205111254_MoveTimezonesToTenantCatalog : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_Airport_Timezone_TimezoneCode",
            schema: "metadata",
            table: "Airport");

        migrationBuilder.DropTable(
            name: "Timezone",
            schema: "metadata");

        migrationBuilder.DropIndex(
            name: "IX_Airport_TimezoneCode",
            schema: "metadata",
            table: "Airport");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Timezone",
            schema: "metadata",
            columns: table => new
            {
                Code = table.Column<string>(type: "citext", maxLength: 50, nullable: false),
                Description = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Timezone", x => x.Code);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Airport_TimezoneCode",
            schema: "metadata",
            table: "Airport",
            column: "TimezoneCode");

        migrationBuilder.AddForeignKey(
            name: "FK_Airport_Timezone_TimezoneCode",
            schema: "metadata",
            table: "Airport",
            column: "TimezoneCode",
            principalSchema: "metadata",
            principalTable: "Timezone",
            principalColumn: "Code");
    }
}
