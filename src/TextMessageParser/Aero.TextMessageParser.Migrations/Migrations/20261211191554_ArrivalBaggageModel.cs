using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Aero.TextMessageParser.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261211191554_ArrivalBaggageModel : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ParsedArrivalBaggages",
            schema: "ops",
            columns: table => new
            {
                Id = table.Column<long>(type: "BIGINT", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                TagNumber = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                AirlineCode = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                FlightNumber = table.Column<string>(type: "character varying(6)", maxLength: 6, nullable: false),
                FlightDate = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                OriginAirport = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                InboundClass = table.Column<char>(type: "character(1)", nullable: true),
                ArrivalAirport = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                SourceIndicator = table.Column<char>(type: "character(1)", nullable: true),
                WeightIndicator = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                CheckedBagCount = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                CheckedWeight = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                UncheckedWeight = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                WeightUnit = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                Status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                StatusChangedAtUtc = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: false),
                ProcessingData = table.Column<string>(type: "jsonb", nullable: true),
                PassengerId = table.Column<long>(type: "BIGINT", nullable: true),
                LastTextMessageId = table.Column<long>(type: "BIGINT", nullable: false),
                LastMessageAtUtc = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: false),
                LastPartNumber = table.Column<int>(type: "integer", nullable: false),
                CreatedAtUtc = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: false),
                UpdatedAtUtc = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ParsedArrivalBaggageId", x => x.Id);
                table.ForeignKey(
                    name: "FK_ParsedArrivalBaggages_ParsedPassengers_PassengerId",
                    column: x => x.PassengerId,
                    principalSchema: "ops",
                    principalTable: "ParsedPassengers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateTable(
            name: "ArrivalBaggageEvents",
            schema: "ops",
            columns: table => new
            {
                Id = table.Column<long>(type: "BIGINT", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                ParsedArrivalBaggageId = table.Column<long>(type: "BIGINT", nullable: true),
                TagNumber = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                MessageType = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                TextMessageId = table.Column<long>(type: "BIGINT", nullable: false),
                EventTimeUtc = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: false),
                PartNumber = table.Column<int>(type: "integer", nullable: false),
                Applied = table.Column<bool>(type: "boolean", nullable: false),
                AckRequest = table.Column<char>(type: "character(1)", nullable: true),
                SourceIndicator = table.Column<char>(type: "character(1)", nullable: true),
                SourceAirport = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                AirlineCode = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                FlightNumber = table.Column<string>(type: "character varying(6)", maxLength: 6, nullable: false),
                FlightDate = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                Origin = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                Data = table.Column<string>(type: "jsonb", nullable: false),
                CreatedAtUtc = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: false),
                IsConsumed = table.Column<bool>(type: "boolean", nullable: false),
                ConsumedAt = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ArrivalBaggageEventId", x => x.Id);
                table.ForeignKey(
                    name: "FK_ArrivalBaggageEvents_ParsedArrivalBaggages_ParsedArrivalBag~",
                    column: x => x.ParsedArrivalBaggageId,
                    principalSchema: "ops",
                    principalTable: "ParsedArrivalBaggages",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_ArrivalBaggageEvents_TextMessages_TextMessageId",
                    column: x => x.TextMessageId,
                    principalSchema: "ops",
                    principalTable: "TextMessages",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ArrivalBaggageEvents_ParsedArrivalBaggageId",
            schema: "ops",
            table: "ArrivalBaggageEvents",
            column: "ParsedArrivalBaggageId");

        migrationBuilder.CreateIndex(
            name: "IX_ArrivalBaggageEvents_TagNumber",
            schema: "ops",
            table: "ArrivalBaggageEvents",
            column: "TagNumber");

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

        migrationBuilder.CreateIndex(
            name: "IX_ParsedArrivalBaggages_AirlineCode_FlightNumber_FlightDate",
            schema: "ops",
            table: "ParsedArrivalBaggages",
            columns: new[] { "AirlineCode", "FlightNumber", "FlightDate" });

        migrationBuilder.CreateIndex(
            name: "IX_ParsedArrivalBaggages_PassengerId",
            schema: "ops",
            table: "ParsedArrivalBaggages",
            column: "PassengerId");

        migrationBuilder.CreateIndex(
            name: "UX_ParsedArrivalBaggages_Tag_Flight",
            schema: "ops",
            table: "ParsedArrivalBaggages",
            columns: new[] { "TagNumber", "AirlineCode", "FlightNumber", "FlightDate" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ArrivalBaggageEvents",
            schema: "ops");

        migrationBuilder.DropTable(
            name: "ParsedArrivalBaggages",
            schema: "ops");
    }
}
