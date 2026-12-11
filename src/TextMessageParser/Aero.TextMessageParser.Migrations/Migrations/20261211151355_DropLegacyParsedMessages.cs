using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Aero.TextMessageParser.Migrations.Migrations;

/// <summary>
/// Drops the ParsedMessages row-per-message tables that ParsedBaggageModel replaced. It refuses to run when the conversion
/// left a gap: every old row must have a bag event, and every old bag tag a bag. Down recreates the empty tables.
/// </summary>
public partial class _20261211151355_DropLegacyParsedMessages : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DO $$
            DECLARE missing bigint;
            BEGIN
                SELECT COUNT(*) INTO missing FROM messages."ParsedMessages" pm
                WHERE NOT EXISTS (SELECT 1 FROM messages."BaggageEvents" e WHERE e."TextMessageId" = pm."TextMessageId");
                IF missing > 0 THEN
                    RAISE EXCEPTION 'Cannot drop ParsedMessages: % rows have no BaggageEvents row', missing;
                END IF;

                SELECT COUNT(*) INTO missing FROM messages."ParsedBagTags" bt
                JOIN messages."ParsedMessages" pm ON pm."Id" = bt."ParsedMessageId"
                WHERE NOT EXISTS (SELECT 1 FROM messages."ParsedBaggages" b
                                  WHERE b."TagNumber" = bt."BagTag" AND b."AirlineCode" = pm."AirlineCode"
                                    AND b."FlightNumber" = pm."FlightNumber" AND b."FlightDate" = pm."FlightDate");
                IF missing > 0 THEN
                    RAISE EXCEPTION 'Cannot drop ParsedBagTags: % bag tags have no ParsedBaggages row', missing;
                END IF;
            END $$;
            """);

        migrationBuilder.DropTable(
            name: "ParsedBagTags",
            schema: "messages");

        migrationBuilder.DropTable(
            name: "ParsedOnwardFlights",
            schema: "messages");

        migrationBuilder.DropTable(
            name: "ParsedMessages",
            schema: "messages");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ParsedMessages",
            schema: "messages",
            columns: table => new
            {
                Id = table.Column<long>(type: "BIGINT", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                AckRequest = table.Column<char>(type: "character(1)", nullable: true),
                AirlineCode = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                AuthorityToLoad = table.Column<bool>(type: "boolean", nullable: true),
                AuthorityToTransport = table.Column<bool>(type: "boolean", nullable: true),
                BagHeight = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                BagLength = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                BagTagStatus = table.Column<bool>(type: "boolean", nullable: true),
                BagWidth = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                BaggageTypeCode = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                CheckedBagCount = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                CheckedWeight = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                ConsumedAt = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: true),
                CreatedAtUtc = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: false),
                Destination = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                FlightDate = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                FlightNumber = table.Column<string>(type: "character varying(6)", maxLength: 6, nullable: false),
                IsConsumed = table.Column<bool>(type: "boolean", nullable: false),
                MessageType = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                PassengerClass = table.Column<char>(type: "character(1)", nullable: true),
                PassengerName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                PassengerProfileStatus = table.Column<char>(type: "character(1)", nullable: true),
                PassengerSecurityNumber = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                PassengerSequenceNumber = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                PassengerStatus = table.Column<char>(type: "character(1)", nullable: true),
                SeatNumber = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: true),
                SourceAirport = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                SourceIndicator = table.Column<char>(type: "character(1)", nullable: true),
                TextMessageId = table.Column<long>(type: "BIGINT", nullable: false),
                UncheckedWeight = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                WeightIndicator = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                WeightUnit = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ParsedMessageId", x => x.Id);
                table.ForeignKey(
                    name: "FK_ParsedMessages_TextMessages_TextMessageId",
                    column: x => x.TextMessageId,
                    principalSchema: "messages",
                    principalTable: "TextMessages",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "ParsedBagTags",
            schema: "messages",
            columns: table => new
            {
                Id = table.Column<long>(type: "BIGINT", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                BagTag = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                ParsedMessageId = table.Column<long>(type: "BIGINT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ParsedBagTagId", x => x.Id);
                table.ForeignKey(
                    name: "FK_ParsedBagTags_ParsedMessages_ParsedMessageId",
                    column: x => x.ParsedMessageId,
                    principalSchema: "messages",
                    principalTable: "ParsedMessages",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "ParsedOnwardFlights",
            schema: "messages",
            columns: table => new
            {
                Id = table.Column<long>(type: "BIGINT", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                AirlineCode = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                Class = table.Column<char>(type: "character(1)", nullable: true),
                Destination = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                FlightDate = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                FlightNumber = table.Column<string>(type: "character varying(6)", maxLength: 6, nullable: false),
                ParsedMessageId = table.Column<long>(type: "BIGINT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ParsedOnwardFlightId", x => x.Id);
                table.ForeignKey(
                    name: "FK_ParsedOnwardFlights_ParsedMessages_ParsedMessageId",
                    column: x => x.ParsedMessageId,
                    principalSchema: "messages",
                    principalTable: "ParsedMessages",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ParsedBagTags_BagTag",
            schema: "messages",
            table: "ParsedBagTags",
            column: "BagTag");

        migrationBuilder.CreateIndex(
            name: "IX_ParsedBagTags_ParsedMessageId",
            schema: "messages",
            table: "ParsedBagTags",
            column: "ParsedMessageId");

        migrationBuilder.CreateIndex(
            name: "IX_ParsedMessages_AirlineCode_FlightNumber_FlightDate",
            schema: "messages",
            table: "ParsedMessages",
            columns: new[] { "AirlineCode", "FlightNumber", "FlightDate" });

        migrationBuilder.CreateIndex(
            name: "IX_ParsedMessages_TextMessageId",
            schema: "messages",
            table: "ParsedMessages",
            column: "TextMessageId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_ParsedMessages_Unconsumed",
            schema: "messages",
            table: "ParsedMessages",
            column: "Id",
            filter: "\"IsConsumed\" = false");

        migrationBuilder.CreateIndex(
            name: "IX_ParsedOnwardFlights_ParsedMessageId",
            schema: "messages",
            table: "ParsedOnwardFlights",
            column: "ParsedMessageId");
    }
}
