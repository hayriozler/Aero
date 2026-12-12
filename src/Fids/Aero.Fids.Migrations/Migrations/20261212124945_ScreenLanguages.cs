using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aero.Fids.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261212124945_ScreenLanguages : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<string>(
            name: "Language",
            table: "DisplayClient",
            type: "character varying(10)",
            maxLength: 10,
            nullable: true,
            oldClrType: typeof(string),
            oldType: "character varying(5)",
            oldMaxLength: 5,
            oldNullable: true);

        migrationBuilder.CreateTable(
            name: "ScreenLanguage",
            columns: table => new
            {
                Code = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                Name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                IsRightToLeft = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ScreenLanguage", x => x.Code);
            });

        migrationBuilder.CreateTable(
            name: "ScreenTranslation",
            columns: table => new
            {
                LanguageCode = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                Key = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                Text = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                IsHidden = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ScreenTranslation", x => new { x.LanguageCode, x.Key });
                table.ForeignKey(
                    name: "FK_ScreenTranslation_ScreenLanguage_LanguageCode",
                    column: x => x.LanguageCode,
                    principalTable: "ScreenLanguage",
                    principalColumn: "Code",
                    onDelete: ReferentialAction.Cascade);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ScreenTranslation");

        migrationBuilder.DropTable(
            name: "ScreenLanguage");

        migrationBuilder.AlterColumn<string>(
            name: "Language",
            table: "DisplayClient",
            type: "character varying(5)",
            maxLength: 5,
            nullable: true,
            oldClrType: typeof(string),
            oldType: "character varying(10)",
            oldMaxLength: 10,
            oldNullable: true);
    }
}
