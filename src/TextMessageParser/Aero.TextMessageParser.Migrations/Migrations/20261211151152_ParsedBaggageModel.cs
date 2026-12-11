using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Aero.TextMessageParser.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261211151152_ParsedBaggageModel : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "DuplicateCount",
            schema: "messages",
            table: "TextMessages",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<DateTime>(
            name: "LastReceivedAt",
            schema: "messages",
            table: "TextMessages",
            type: "TIMESTAMPTZ",
            nullable: false,
            defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

        migrationBuilder.AddColumn<string>(
            name: "MessageType",
            schema: "messages",
            table: "TextMessages",
            type: "character varying(10)",
            maxLength: 10,
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "SenderKey",
            schema: "messages",
            table: "TextMessages",
            type: "character varying(100)",
            maxLength: 100,
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "TextHash",
            schema: "messages",
            table: "TextMessages",
            type: "character varying(80)",
            maxLength: 80,
            nullable: false,
            defaultValue: "");

        migrationBuilder.CreateTable(
            name: "ParsedPassengers",
            schema: "messages",
            columns: table => new
            {
                Id = table.Column<long>(type: "BIGINT", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                PassengerKey = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                PnrAddress = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                AirlineCode = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                FlightNumber = table.Column<string>(type: "character varying(6)", maxLength: 6, nullable: false),
                FlightDate = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                Status = table.Column<char>(type: "character(1)", nullable: true),
                SequenceNumber = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                SecurityNumber = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                Class = table.Column<char>(type: "character(1)", nullable: true),
                ProfileStatus = table.Column<char>(type: "character(1)", nullable: true),
                SeatNumber = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: true),
                CreatedAtUtc = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: false),
                UpdatedAtUtc = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ParsedPassengerId", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "ParsedBaggages",
            schema: "messages",
            columns: table => new
            {
                Id = table.Column<long>(type: "BIGINT", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                TagNumber = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                AirlineCode = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                FlightNumber = table.Column<string>(type: "character varying(6)", maxLength: 6, nullable: false),
                FlightDate = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                Destination = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                SourceIndicator = table.Column<char>(type: "character(1)", nullable: true),
                SourceAirport = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                AuthorityToLoad = table.Column<bool>(type: "boolean", nullable: true),
                AuthorityToTransport = table.Column<bool>(type: "boolean", nullable: true),
                BagTagStatus = table.Column<bool>(type: "boolean", nullable: true),
                WeightIndicator = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                CheckedBagCount = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                CheckedWeight = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                UncheckedWeight = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                WeightUnit = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                BagLength = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                BagWidth = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                BagHeight = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                BaggageTypeCode = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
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
                table.PrimaryKey("PK_ParsedBaggageId", x => x.Id);
                table.ForeignKey(
                    name: "FK_ParsedBaggages_ParsedPassengers_PassengerId",
                    column: x => x.PassengerId,
                    principalSchema: "messages",
                    principalTable: "ParsedPassengers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateTable(
            name: "BaggageEvents",
            schema: "messages",
            columns: table => new
            {
                Id = table.Column<long>(type: "BIGINT", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                ParsedBaggageId = table.Column<long>(type: "BIGINT", nullable: true),
                TagNumber = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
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
                Destination = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                Data = table.Column<string>(type: "jsonb", nullable: false),
                CreatedAtUtc = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: false),
                IsConsumed = table.Column<bool>(type: "boolean", nullable: false),
                ConsumedAt = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_BaggageEventId", x => x.Id);
                table.ForeignKey(
                    name: "FK_BaggageEvents_ParsedBaggages_ParsedBaggageId",
                    column: x => x.ParsedBaggageId,
                    principalSchema: "messages",
                    principalTable: "ParsedBaggages",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_BaggageEvents_TextMessages_TextMessageId",
                    column: x => x.TextMessageId,
                    principalSchema: "messages",
                    principalTable: "TextMessages",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "ParsedBaggageOnwards",
            schema: "messages",
            columns: table => new
            {
                Id = table.Column<long>(type: "BIGINT", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                ParsedBaggageId = table.Column<long>(type: "BIGINT", nullable: false),
                AirlineCode = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                FlightNumber = table.Column<string>(type: "character varying(6)", maxLength: 6, nullable: false),
                FlightDate = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                Destination = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                Class = table.Column<char>(type: "character(1)", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ParsedBaggageOnwardId", x => x.Id);
                table.ForeignKey(
                    name: "FK_ParsedBaggageOnwards_ParsedBaggages_ParsedBaggageId",
                    column: x => x.ParsedBaggageId,
                    principalSchema: "messages",
                    principalTable: "ParsedBaggages",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        // Fill the new columns and convert the existing ParsedMessages rows into bags, passengers and events. The old tables
        // stay untouched; the next migration verifies the result and drops them.
        foreach (var statement in LegacyParsedMessagesSql.BeforeDedupIndex)
            migrationBuilder.Sql(statement);

        migrationBuilder.CreateIndex(
            name: "UX_TextMessages_Dedup",
            schema: "messages",
            table: "TextMessages",
            columns: new[] { "SenderKey", "MessageType", "TextHash" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_BaggageEvents_ParsedBaggageId",
            schema: "messages",
            table: "BaggageEvents",
            column: "ParsedBaggageId");

        migrationBuilder.CreateIndex(
            name: "IX_BaggageEvents_TagNumber",
            schema: "messages",
            table: "BaggageEvents",
            column: "TagNumber");

        migrationBuilder.CreateIndex(
            name: "IX_BaggageEvents_Unconsumed",
            schema: "messages",
            table: "BaggageEvents",
            column: "Id",
            filter: "\"IsConsumed\" = false AND \"Applied\" = true");

        migrationBuilder.CreateIndex(
            name: "UX_BaggageEvents_Message_Tag",
            schema: "messages",
            table: "BaggageEvents",
            columns: new[] { "TextMessageId", "TagNumber" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_ParsedBaggageOnwards_ParsedBaggageId",
            schema: "messages",
            table: "ParsedBaggageOnwards",
            column: "ParsedBaggageId");

        migrationBuilder.CreateIndex(
            name: "IX_ParsedBaggages_AirlineCode_FlightNumber_FlightDate",
            schema: "messages",
            table: "ParsedBaggages",
            columns: new[] { "AirlineCode", "FlightNumber", "FlightDate" });

        migrationBuilder.CreateIndex(
            name: "IX_ParsedBaggages_PassengerId",
            schema: "messages",
            table: "ParsedBaggages",
            column: "PassengerId");

        migrationBuilder.CreateIndex(
            name: "UX_ParsedBaggages_Tag_Flight",
            schema: "messages",
            table: "ParsedBaggages",
            columns: new[] { "TagNumber", "AirlineCode", "FlightNumber", "FlightDate" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_ParsedPassengers_PnrAddress",
            schema: "messages",
            table: "ParsedPassengers",
            column: "PnrAddress");

        migrationBuilder.CreateIndex(
            name: "UX_ParsedPassengers_Key",
            schema: "messages",
            table: "ParsedPassengers",
            column: "PassengerKey",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "BaggageEvents",
            schema: "messages");

        migrationBuilder.DropTable(
            name: "ParsedBaggageOnwards",
            schema: "messages");

        migrationBuilder.DropTable(
            name: "ParsedBaggages",
            schema: "messages");

        migrationBuilder.DropTable(
            name: "ParsedPassengers",
            schema: "messages");

        migrationBuilder.DropIndex(
            name: "UX_TextMessages_Dedup",
            schema: "messages",
            table: "TextMessages");

        migrationBuilder.DropColumn(
            name: "DuplicateCount",
            schema: "messages",
            table: "TextMessages");

        migrationBuilder.DropColumn(
            name: "LastReceivedAt",
            schema: "messages",
            table: "TextMessages");

        migrationBuilder.DropColumn(
            name: "MessageType",
            schema: "messages",
            table: "TextMessages");

        migrationBuilder.DropColumn(
            name: "SenderKey",
            schema: "messages",
            table: "TextMessages");

        migrationBuilder.DropColumn(
            name: "TextHash",
            schema: "messages",
            table: "TextMessages");
    }
}
