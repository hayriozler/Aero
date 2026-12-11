using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aero.TextMessageParser.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261211185710_MoveSchemaToOps : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "ops");

        migrationBuilder.RenameTable(
            name: "TextMessages",
            schema: "messages",
            newName: "TextMessages",
            newSchema: "ops");

        migrationBuilder.RenameTable(
            name: "ParsedPassengers",
            schema: "messages",
            newName: "ParsedPassengers",
            newSchema: "ops");

        migrationBuilder.RenameTable(
            name: "ParsedFlights",
            schema: "messages",
            newName: "ParsedFlights",
            newSchema: "ops");

        migrationBuilder.RenameTable(
            name: "ParsedBaggages",
            schema: "messages",
            newName: "ParsedBaggages",
            newSchema: "ops");

        migrationBuilder.RenameTable(
            name: "ParsedBaggageOnwards",
            schema: "messages",
            newName: "ParsedBaggageOnwards",
            newSchema: "ops");

        migrationBuilder.RenameTable(
            name: "MessageErrors",
            schema: "messages",
            newName: "MessageErrors",
            newSchema: "ops");

        migrationBuilder.RenameTable(
            name: "FlightEvents",
            schema: "messages",
            newName: "FlightEvents",
            newSchema: "ops");

        migrationBuilder.RenameTable(
            name: "ElementErrors",
            schema: "messages",
            newName: "ElementErrors",
            newSchema: "ops");

        migrationBuilder.RenameTable(
            name: "BaggageEvents",
            schema: "messages",
            newName: "BaggageEvents",
            newSchema: "ops");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "messages");

        migrationBuilder.RenameTable(
            name: "TextMessages",
            schema: "ops",
            newName: "TextMessages",
            newSchema: "messages");

        migrationBuilder.RenameTable(
            name: "ParsedPassengers",
            schema: "ops",
            newName: "ParsedPassengers",
            newSchema: "messages");

        migrationBuilder.RenameTable(
            name: "ParsedFlights",
            schema: "ops",
            newName: "ParsedFlights",
            newSchema: "messages");

        migrationBuilder.RenameTable(
            name: "ParsedBaggages",
            schema: "ops",
            newName: "ParsedBaggages",
            newSchema: "messages");

        migrationBuilder.RenameTable(
            name: "ParsedBaggageOnwards",
            schema: "ops",
            newName: "ParsedBaggageOnwards",
            newSchema: "messages");

        migrationBuilder.RenameTable(
            name: "MessageErrors",
            schema: "ops",
            newName: "MessageErrors",
            newSchema: "messages");

        migrationBuilder.RenameTable(
            name: "FlightEvents",
            schema: "ops",
            newName: "FlightEvents",
            newSchema: "messages");

        migrationBuilder.RenameTable(
            name: "ElementErrors",
            schema: "ops",
            newName: "ElementErrors",
            newSchema: "messages");

        migrationBuilder.RenameTable(
            name: "BaggageEvents",
            schema: "ops",
            newName: "BaggageEvents",
            newSchema: "messages");
    }
}
