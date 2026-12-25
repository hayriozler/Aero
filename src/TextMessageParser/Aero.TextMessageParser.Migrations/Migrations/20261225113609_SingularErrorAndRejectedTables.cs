using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aero.TextMessageParser.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261225113609_SingularErrorAndRejectedTables : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Plain renames: the rows are kept.
        migrationBuilder.RenameTable(name: "ElementErrors", schema: "ops", newName: "ParsedElementError", newSchema: "ops");
        migrationBuilder.RenameIndex(name: "IX_ElementErrors_MessageId", schema: "ops", table: "ParsedElementError", newName: "IX_ParsedElementError_MessageId");
        migrationBuilder.RenameIndex(name: "PK_ElementErrorId", schema: "ops", table: "ParsedElementError", newName: "PK_ParsedElementErrorId");
        migrationBuilder.Sql("""ALTER TABLE ops."ParsedElementError" RENAME CONSTRAINT "FK_ElementErrors_TextMessages_MessageId" TO "FK_ParsedElementError_TextMessages_MessageId";""");

        migrationBuilder.RenameTable(name: "ParsedMessageErrors", schema: "ops", newName: "ParsedMessageError", newSchema: "ops");
        migrationBuilder.RenameIndex(name: "IX_ParsedMessageErrors_MessageId", schema: "ops", table: "ParsedMessageError", newName: "IX_ParsedMessageError_MessageId");
        migrationBuilder.Sql("""ALTER TABLE ops."ParsedMessageError" RENAME CONSTRAINT "FK_ParsedMessageErrors_TextMessages_MessageId" TO "FK_ParsedMessageError_TextMessages_MessageId";""");

        migrationBuilder.RenameTable(name: "RejectedMessages", schema: "ops", newName: "RejectedMessage", newSchema: "ops");
        migrationBuilder.RenameIndex(name: "IX_RejectedMessages_CreatedAtUtc", schema: "ops", table: "RejectedMessage", newName: "IX_RejectedMessage_CreatedAtUtc");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.RenameIndex(name: "IX_RejectedMessage_CreatedAtUtc", schema: "ops", table: "RejectedMessage", newName: "IX_RejectedMessages_CreatedAtUtc");
        migrationBuilder.RenameTable(name: "RejectedMessage", schema: "ops", newName: "RejectedMessages", newSchema: "ops");

        migrationBuilder.Sql("""ALTER TABLE ops."ParsedMessageError" RENAME CONSTRAINT "FK_ParsedMessageError_TextMessages_MessageId" TO "FK_ParsedMessageErrors_TextMessages_MessageId";""");
        migrationBuilder.RenameIndex(name: "IX_ParsedMessageError_MessageId", schema: "ops", table: "ParsedMessageError", newName: "IX_ParsedMessageErrors_MessageId");
        migrationBuilder.RenameTable(name: "ParsedMessageError", schema: "ops", newName: "ParsedMessageErrors", newSchema: "ops");

        migrationBuilder.Sql("""ALTER TABLE ops."ParsedElementError" RENAME CONSTRAINT "FK_ParsedElementError_TextMessages_MessageId" TO "FK_ElementErrors_TextMessages_MessageId";""");
        migrationBuilder.RenameIndex(name: "PK_ParsedElementErrorId", schema: "ops", table: "ParsedElementError", newName: "PK_ElementErrorId");
        migrationBuilder.RenameIndex(name: "IX_ParsedElementError_MessageId", schema: "ops", table: "ParsedElementError", newName: "IX_ElementErrors_MessageId");
        migrationBuilder.RenameTable(name: "ParsedElementError", schema: "ops", newName: "ElementErrors", newSchema: "ops");
    }
}
