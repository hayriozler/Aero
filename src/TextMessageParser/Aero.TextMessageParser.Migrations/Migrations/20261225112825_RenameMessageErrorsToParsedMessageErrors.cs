using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aero.TextMessageParser.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261225112825_RenameMessageErrorsToParsedMessageErrors : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Plain renames: the rows are kept.
        migrationBuilder.RenameTable(name: "MessageErrors", schema: "ops", newName: "ParsedMessageErrors", newSchema: "ops");
        migrationBuilder.RenameIndex(name: "IX_MessageErrors_MessageId", schema: "ops", table: "ParsedMessageErrors", newName: "IX_ParsedMessageErrors_MessageId");
        migrationBuilder.RenameIndex(name: "PK_MessageErrorId", schema: "ops", table: "ParsedMessageErrors", newName: "PK_ParsedMessageErrorId");
        migrationBuilder.Sql("""ALTER TABLE ops."ParsedMessageErrors" RENAME CONSTRAINT "FK_MessageErrors_TextMessages_MessageId" TO "FK_ParsedMessageErrors_TextMessages_MessageId";""");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""ALTER TABLE ops."ParsedMessageErrors" RENAME CONSTRAINT "FK_ParsedMessageErrors_TextMessages_MessageId" TO "FK_MessageErrors_TextMessages_MessageId";""");
        migrationBuilder.RenameIndex(name: "PK_ParsedMessageErrorId", schema: "ops", table: "ParsedMessageErrors", newName: "PK_MessageErrorId");
        migrationBuilder.RenameIndex(name: "IX_ParsedMessageErrors_MessageId", schema: "ops", table: "ParsedMessageErrors", newName: "IX_MessageErrors_MessageId");
        migrationBuilder.RenameTable(name: "ParsedMessageErrors", schema: "ops", newName: "MessageErrors", newSchema: "ops");
    }
}
