using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aero.TextMessageParser.Migrations.Migrations;

/// <summary>
/// The bag feeds deliver a BPM also when it was not applied, so the two "unconsumed" indexes hold those rows too. A BPM can name one
/// bag on two flights, so an event is unique per message, bag and flight. Going back (Down) fails once such a message is stored.
/// </summary>
public partial class _20261212181235_BpmFeed : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_DepartureBaggageEvents_Unconsumed",
            schema: "ops",
            table: "DepartureBaggageEvents");

        migrationBuilder.DropIndex(
            name: "UX_DepartureBaggageEvents_Message_Tag",
            schema: "ops",
            table: "DepartureBaggageEvents");

        migrationBuilder.DropIndex(
            name: "IX_ArrivalBaggageEvents_Unconsumed",
            schema: "ops",
            table: "ArrivalBaggageEvents");

        migrationBuilder.DropIndex(
            name: "UX_ArrivalBaggageEvents_Message_Tag",
            schema: "ops",
            table: "ArrivalBaggageEvents");

        migrationBuilder.CreateIndex(
            name: "IX_DepartureBaggageEvents_Unconsumed",
            schema: "ops",
            table: "DepartureBaggageEvents",
            column: "Id",
            filter: "\"IsConsumed\" = false AND (\"Applied\" = true OR \"MessageType\" = 'BPM')");

        migrationBuilder.CreateIndex(
            name: "UX_DepartureBaggageEvents_Message_Tag",
            schema: "ops",
            table: "DepartureBaggageEvents",
            columns: new[] { "TextMessageId", "TagNumber", "AirlineCode", "FlightNumber", "FlightDate" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_ArrivalBaggageEvents_Unconsumed",
            schema: "ops",
            table: "ArrivalBaggageEvents",
            column: "Id",
            filter: "\"IsConsumed\" = false AND (\"Applied\" = true OR \"MessageType\" = 'BPM')");

        migrationBuilder.CreateIndex(
            name: "UX_ArrivalBaggageEvents_Message_Tag",
            schema: "ops",
            table: "ArrivalBaggageEvents",
            columns: new[] { "TextMessageId", "TagNumber", "AirlineCode", "FlightNumber", "FlightDate" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_DepartureBaggageEvents_Unconsumed",
            schema: "ops",
            table: "DepartureBaggageEvents");

        migrationBuilder.DropIndex(
            name: "UX_DepartureBaggageEvents_Message_Tag",
            schema: "ops",
            table: "DepartureBaggageEvents");

        migrationBuilder.DropIndex(
            name: "IX_ArrivalBaggageEvents_Unconsumed",
            schema: "ops",
            table: "ArrivalBaggageEvents");

        migrationBuilder.DropIndex(
            name: "UX_ArrivalBaggageEvents_Message_Tag",
            schema: "ops",
            table: "ArrivalBaggageEvents");

        migrationBuilder.CreateIndex(
            name: "IX_DepartureBaggageEvents_Unconsumed",
            schema: "ops",
            table: "DepartureBaggageEvents",
            column: "Id",
            filter: "\"IsConsumed\" = false AND \"Applied\" = true");

        migrationBuilder.CreateIndex(
            name: "UX_DepartureBaggageEvents_Message_Tag",
            schema: "ops",
            table: "DepartureBaggageEvents",
            columns: new[] { "TextMessageId", "TagNumber" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_ArrivalBaggageEvents_Unconsumed",
            schema: "ops",
            table: "ArrivalBaggageEvents",
            column: "Id",
            filter: "\"IsConsumed\" = false AND \"Applied\" = true");

        migrationBuilder.CreateIndex(
            name: "UX_ArrivalBaggageEvents_Message_Tag",
            schema: "ops",
            table: "ArrivalBaggageEvents",
            columns: new[] { "TextMessageId", "TagNumber" },
            unique: true);
    }
}
