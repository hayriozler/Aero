using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aero.Fids.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261207094045_DisplayClientLanguage : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "Language",
            table: "DisplayClient",
            type: "character varying(5)",
            maxLength: 5,
            nullable: true);

        // The texts of the screens are no longer edited per tenant: they come in a language of the screen's own.
        migrationBuilder.Sql("DELETE FROM \"FidsSetting\" WHERE \"Key\" = 'Display.ScreenTexts';");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "Language",
            table: "DisplayClient");
    }
}
