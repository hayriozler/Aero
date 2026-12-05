using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aero.Fids.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261204143104_DisplayClientScreenCount : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "ScreenCount",
            table: "DisplayClient",
            type: "integer",
            nullable: false,
            defaultValue: 1);

        // A bank used to be one display client per screen sharing a BankName. It is now one display client named
        // after the bank, with ScreenCount screens: add that client, then remove the per-screen ones.
        migrationBuilder.Sql("""
            INSERT INTO "DisplayClient" ("Name", "Type", "Location", "IsActive", "CreatedAt", "ScreenCount")
            SELECT "BankName", MIN("Type"), MIN("Location"), BOOL_OR("IsActive"), NOW(), COUNT(*)
            FROM "DisplayClient"
            WHERE "BankName" IS NOT NULL
              AND NOT EXISTS (SELECT 1 FROM "DisplayClient" d WHERE d."Name" = "DisplayClient"."BankName")
            GROUP BY "BankName";

            DELETE FROM "DisplayClient" WHERE "BankName" IS NOT NULL AND "Name" <> "BankName";
            """);

        migrationBuilder.DropColumn(
            name: "BankName",
            table: "DisplayClient");

        migrationBuilder.DropColumn(
            name: "BankPosition",
            table: "DisplayClient");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "ScreenCount",
            table: "DisplayClient");

        migrationBuilder.AddColumn<string>(
            name: "BankName",
            table: "DisplayClient",
            type: "character varying(100)",
            maxLength: 100,
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "BankPosition",
            table: "DisplayClient",
            type: "integer",
            nullable: true);
    }
}
