using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Aero.TextMessageParser.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261211175832_ParsedFlightModel : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ParsedFlights",
            schema: "messages",
            columns: table => new
            {
                Id = table.Column<long>(type: "BIGINT", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                AirlineCode = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                FlightNumber = table.Column<string>(type: "character varying(6)", maxLength: 6, nullable: false),
                FlightDate = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                Airport = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                State = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                StateChangedAtUtc = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: false),
                OpenedAtUtc = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: true),
                ClosedAtUtc = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: true),
                LastTextMessageId = table.Column<long>(type: "BIGINT", nullable: false),
                LastMessageAtUtc = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: false),
                LastPartNumber = table.Column<int>(type: "integer", nullable: false),
                CreatedAtUtc = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: false),
                UpdatedAtUtc = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ParsedFlightId", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "FlightEvents",
            schema: "messages",
            columns: table => new
            {
                Id = table.Column<long>(type: "BIGINT", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                ParsedFlightId = table.Column<long>(type: "BIGINT", nullable: true),
                MessageType = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                TextMessageId = table.Column<long>(type: "BIGINT", nullable: false),
                EventTimeUtc = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: false),
                PartNumber = table.Column<int>(type: "integer", nullable: false),
                Applied = table.Column<bool>(type: "boolean", nullable: false),
                AckRequest = table.Column<char>(type: "character(1)", nullable: true),
                SourceIndicator = table.Column<char>(type: "character(1)", nullable: true),
                AirlineCode = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                FlightNumber = table.Column<string>(type: "character varying(6)", maxLength: 6, nullable: false),
                FlightDate = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                Airport = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                CreatedAtUtc = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: false),
                IsConsumed = table.Column<bool>(type: "boolean", nullable: false),
                ConsumedAt = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FlightEventId", x => x.Id);
                table.ForeignKey(
                    name: "FK_FlightEvents_ParsedFlights_ParsedFlightId",
                    column: x => x.ParsedFlightId,
                    principalSchema: "messages",
                    principalTable: "ParsedFlights",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_FlightEvents_TextMessages_TextMessageId",
                    column: x => x.TextMessageId,
                    principalSchema: "messages",
                    principalTable: "TextMessages",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_FlightEvents_ParsedFlightId",
            schema: "messages",
            table: "FlightEvents",
            column: "ParsedFlightId");

        migrationBuilder.CreateIndex(
            name: "IX_FlightEvents_Unconsumed",
            schema: "messages",
            table: "FlightEvents",
            column: "Id",
            filter: "\"IsConsumed\" = false AND \"Applied\" = true");

        migrationBuilder.CreateIndex(
            name: "UX_FlightEvents_Message",
            schema: "messages",
            table: "FlightEvents",
            column: "TextMessageId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "UX_ParsedFlights_Flight",
            schema: "messages",
            table: "ParsedFlights",
            columns: new[] { "AirlineCode", "FlightNumber", "FlightDate", "Airport" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "FlightEvents",
            schema: "messages");

        migrationBuilder.DropTable(
            name: "ParsedFlights",
            schema: "messages");
    }
}
