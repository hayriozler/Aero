using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aero.TextMessageParser.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261212180224_TextMessageDuplicateWindow : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "UX_TextMessages_Dedup",
            schema: "ops",
            table: "TextMessages");

        migrationBuilder.AddColumn<int>(
            name: "DedupSequence",
            schema: "ops",
            table: "TextMessages",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.CreateIndex(
            name: "UX_TextMessages_Dedup",
            schema: "ops",
            table: "TextMessages",
            columns: new[] { "SenderKey", "MessageType", "TextHash", "DedupSequence" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "UX_TextMessages_Dedup",
            schema: "ops",
            table: "TextMessages");

        // The old index allows one row per text. Rows stored again after the duplicate window keep their data; all but the newest
        // of each text get the "#<id>" suffix that folded legacy copies already carry, so the old intake finds the newest.
        migrationBuilder.Sql("""
            UPDATE ops."TextMessages" AS t
            SET "TextHash" = t."TextHash" || '#' || t."Id"
            WHERE EXISTS (
                SELECT 1 FROM ops."TextMessages" AS n
                WHERE n."SenderKey" = t."SenderKey" AND n."MessageType" = t."MessageType" AND n."TextHash" = t."TextHash"
                  AND n."DedupSequence" > t."DedupSequence")
            """);

        migrationBuilder.DropColumn(
            name: "DedupSequence",
            schema: "ops",
            table: "TextMessages");

        migrationBuilder.CreateIndex(
            name: "UX_TextMessages_Dedup",
            schema: "ops",
            table: "TextMessages",
            columns: new[] { "SenderKey", "MessageType", "TextHash" },
            unique: true);
    }
}
