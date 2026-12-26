using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aero.TextMessageParser.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261225114330_SingularTableNames : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_ArrivalBaggageEvents_TextMessages_TextMessageId",
            schema: "ops",
            table: "ArrivalBaggageEvents");

        migrationBuilder.DropForeignKey(
            name: "FK_DepartureBaggageEvents_TextMessages_TextMessageId",
            schema: "ops",
            table: "DepartureBaggageEvents");

        migrationBuilder.DropForeignKey(
            name: "FK_DepartureFlightEvents_TextMessages_TextMessageId",
            schema: "ops",
            table: "DepartureFlightEvents");

        migrationBuilder.DropForeignKey(
            name: "FK_ParsedElementError_TextMessages_MessageId",
            schema: "ops",
            table: "ParsedElementError");

        migrationBuilder.DropForeignKey(
            name: "FK_ParsedMessageError_TextMessages_MessageId",
            schema: "ops",
            table: "ParsedMessageError");

        migrationBuilder.RenameTable(
            name: "TextMessages",
            schema: "ops",
            newName: "TextMessage",
            newSchema: "ops");

        migrationBuilder.RenameTable(
            name: "DepartureFlightEvents",
            schema: "ops",
            newName: "DepartureFlightEvent",
            newSchema: "ops");

        migrationBuilder.RenameTable(
            name: "DepartureBaggageEvents",
            schema: "ops",
            newName: "DepartureBaggageEvent",
            newSchema: "ops");

        migrationBuilder.RenameTable(
            name: "ArrivalBaggageEvents",
            schema: "ops",
            newName: "ArrivalBaggageEvent",
            newSchema: "ops");

        migrationBuilder.RenameIndex(
            name: "IX_TextMessages_Header_Identifier_Header_SecondaryIdentifier_H~",
            schema: "ops",
            table: "TextMessage",
            newName: "IX_TextMessage_Header_Identifier_Header_SecondaryIdentifier_He~");

        migrationBuilder.RenameIndex(
            name: "IX_DepartureBaggageEvents_TagNumber",
            schema: "ops",
            table: "DepartureBaggageEvent",
            newName: "IX_DepartureBaggageEvent_TagNumber");

        migrationBuilder.RenameIndex(
            name: "IX_ArrivalBaggageEvents_TagNumber",
            schema: "ops",
            table: "ArrivalBaggageEvent",
            newName: "IX_ArrivalBaggageEvent_TagNumber");

        migrationBuilder.AddForeignKey(
            name: "FK_ArrivalBaggageEvent_TextMessage_TextMessageId",
            schema: "ops",
            table: "ArrivalBaggageEvent",
            column: "TextMessageId",
            principalSchema: "ops",
            principalTable: "TextMessage",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_DepartureBaggageEvent_TextMessage_TextMessageId",
            schema: "ops",
            table: "DepartureBaggageEvent",
            column: "TextMessageId",
            principalSchema: "ops",
            principalTable: "TextMessage",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_DepartureFlightEvent_TextMessage_TextMessageId",
            schema: "ops",
            table: "DepartureFlightEvent",
            column: "TextMessageId",
            principalSchema: "ops",
            principalTable: "TextMessage",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_ParsedElementError_TextMessage_MessageId",
            schema: "ops",
            table: "ParsedElementError",
            column: "MessageId",
            principalSchema: "ops",
            principalTable: "TextMessage",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_ParsedMessageError_TextMessage_MessageId",
            schema: "ops",
            table: "ParsedMessageError",
            column: "MessageId",
            principalSchema: "ops",
            principalTable: "TextMessage",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_ArrivalBaggageEvent_TextMessage_TextMessageId",
            schema: "ops",
            table: "ArrivalBaggageEvent");

        migrationBuilder.DropForeignKey(
            name: "FK_DepartureBaggageEvent_TextMessage_TextMessageId",
            schema: "ops",
            table: "DepartureBaggageEvent");

        migrationBuilder.DropForeignKey(
            name: "FK_DepartureFlightEvent_TextMessage_TextMessageId",
            schema: "ops",
            table: "DepartureFlightEvent");

        migrationBuilder.DropForeignKey(
            name: "FK_ParsedElementError_TextMessage_MessageId",
            schema: "ops",
            table: "ParsedElementError");

        migrationBuilder.DropForeignKey(
            name: "FK_ParsedMessageError_TextMessage_MessageId",
            schema: "ops",
            table: "ParsedMessageError");

        migrationBuilder.RenameTable(
            name: "TextMessage",
            schema: "ops",
            newName: "TextMessages",
            newSchema: "ops");

        migrationBuilder.RenameTable(
            name: "DepartureFlightEvent",
            schema: "ops",
            newName: "DepartureFlightEvents",
            newSchema: "ops");

        migrationBuilder.RenameTable(
            name: "DepartureBaggageEvent",
            schema: "ops",
            newName: "DepartureBaggageEvents",
            newSchema: "ops");

        migrationBuilder.RenameTable(
            name: "ArrivalBaggageEvent",
            schema: "ops",
            newName: "ArrivalBaggageEvents",
            newSchema: "ops");

        migrationBuilder.RenameIndex(
            name: "IX_TextMessage_Header_Identifier_Header_SecondaryIdentifier_He~",
            schema: "ops",
            table: "TextMessages",
            newName: "IX_TextMessages_Header_Identifier_Header_SecondaryIdentifier_H~");

        migrationBuilder.RenameIndex(
            name: "IX_DepartureBaggageEvent_TagNumber",
            schema: "ops",
            table: "DepartureBaggageEvents",
            newName: "IX_DepartureBaggageEvents_TagNumber");

        migrationBuilder.RenameIndex(
            name: "IX_ArrivalBaggageEvent_TagNumber",
            schema: "ops",
            table: "ArrivalBaggageEvents",
            newName: "IX_ArrivalBaggageEvents_TagNumber");

        migrationBuilder.AddForeignKey(
            name: "FK_ArrivalBaggageEvents_TextMessages_TextMessageId",
            schema: "ops",
            table: "ArrivalBaggageEvents",
            column: "TextMessageId",
            principalSchema: "ops",
            principalTable: "TextMessages",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_DepartureBaggageEvents_TextMessages_TextMessageId",
            schema: "ops",
            table: "DepartureBaggageEvents",
            column: "TextMessageId",
            principalSchema: "ops",
            principalTable: "TextMessages",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_DepartureFlightEvents_TextMessages_TextMessageId",
            schema: "ops",
            table: "DepartureFlightEvents",
            column: "TextMessageId",
            principalSchema: "ops",
            principalTable: "TextMessages",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_ParsedElementError_TextMessages_MessageId",
            schema: "ops",
            table: "ParsedElementError",
            column: "MessageId",
            principalSchema: "ops",
            principalTable: "TextMessages",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_ParsedMessageError_TextMessages_MessageId",
            schema: "ops",
            table: "ParsedMessageError",
            column: "MessageId",
            principalSchema: "ops",
            principalTable: "TextMessages",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);
    }
}
