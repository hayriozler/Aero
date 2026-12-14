using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Aero.TextMessageParser.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261214114836_Initial : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "ops");

        migrationBuilder.CreateTable(
            name: "TextMessages",
            schema: "ops",
            columns: table => new
            {
                Id = table.Column<long>(type: "BIGINT", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                Header_Identifier = table.Column<string>(type: "VARCHAR", maxLength: 3, nullable: false),
                Header_SecondaryIdentifier = table.Column<string>(type: "VARCHAR", maxLength: 3, nullable: true),
                Header_ChangeOfStatus = table.Column<string>(type: "VARCHAR", maxLength: 3, nullable: true),
                Footer_EndIdentifier = table.Column<string>(type: "VARCHAR", maxLength: 6, nullable: false),
                Message = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: false),
                Status = table.Column<string>(type: "TEXT", maxLength: 10, nullable: false),
                ProcessingStartedAt = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: true),
                ProcessedAtUtc = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: true),
                ReceivedAtUtc = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: false),
                AttemptCount = table.Column<int>(type: "INTEGER", nullable: false, defaultValue: 0),
                SenderKey = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                MessageType = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                TextHash = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                DuplicateCount = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                DedupSequence = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                LastReceivedAt = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: false),
                ProcessingStatus = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false, defaultValue: "RECEIVED"),
                ConsumedAt = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TextMessageId", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "ArrivalBaggageEvents",
            schema: "ops",
            columns: table => new
            {
                Id = table.Column<long>(type: "BIGINT", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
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
                FlightDay = table.Column<DateOnly>(type: "date", nullable: true),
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
                    name: "FK_ArrivalBaggageEvents_TextMessages_TextMessageId",
                    column: x => x.TextMessageId,
                    principalSchema: "ops",
                    principalTable: "TextMessages",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "DepartureBaggageEvents",
            schema: "ops",
            columns: table => new
            {
                Id = table.Column<long>(type: "BIGINT", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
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
                FlightDay = table.Column<DateOnly>(type: "date", nullable: true),
                Destination = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                Data = table.Column<string>(type: "jsonb", nullable: false),
                CreatedAtUtc = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: false),
                IsConsumed = table.Column<bool>(type: "boolean", nullable: false),
                ConsumedAt = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_DepartureBaggageEventId", x => x.Id);
                table.ForeignKey(
                    name: "FK_DepartureBaggageEvents_TextMessages_TextMessageId",
                    column: x => x.TextMessageId,
                    principalSchema: "ops",
                    principalTable: "TextMessages",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "DepartureFlightEvents",
            schema: "ops",
            columns: table => new
            {
                Id = table.Column<long>(type: "BIGINT", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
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
                FlightDay = table.Column<DateOnly>(type: "date", nullable: true),
                Airport = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                Destination = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                Destinations = table.Column<List<string>>(type: "text[]", nullable: false),
                CreatedAtUtc = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: false),
                IsConsumed = table.Column<bool>(type: "boolean", nullable: false),
                ConsumedAt = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_DepartureFlightEventId", x => x.Id);
                table.ForeignKey(
                    name: "FK_DepartureFlightEvents_TextMessages_TextMessageId",
                    column: x => x.TextMessageId,
                    principalSchema: "ops",
                    principalTable: "TextMessages",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "ElementErrors",
            schema: "ops",
            columns: table => new
            {
                Id = table.Column<long>(type: "BIGINT", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                MessageId = table.Column<long>(type: "BIGINT", nullable: false),
                ErrorCode = table.Column<string>(type: "VARCHAR", maxLength: 50, nullable: false),
                ErrorDescription = table.Column<string>(type: "VARCHAR", maxLength: 250, nullable: true),
                CreatedAtUtc = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ElementErrorId", x => x.Id);
                table.ForeignKey(
                    name: "FK_ElementErrors_TextMessages_MessageId",
                    column: x => x.MessageId,
                    principalSchema: "ops",
                    principalTable: "TextMessages",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "MessageErrors",
            schema: "ops",
            columns: table => new
            {
                Id = table.Column<long>(type: "BIGINT", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                MessageId = table.Column<long>(type: "BIGINT", nullable: false),
                ErrorCode = table.Column<string>(type: "VARCHAR", maxLength: 50, nullable: false),
                ErrorDescription = table.Column<string>(type: "VARCHAR", maxLength: 250, nullable: true),
                CreatedAtUtc = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MessageErrorId", x => x.Id);
                table.ForeignKey(
                    name: "FK_MessageErrors_TextMessages_MessageId",
                    column: x => x.MessageId,
                    principalSchema: "ops",
                    principalTable: "TextMessages",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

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
            filter: "\"IsConsumed\" = false AND (\"Applied\" = true OR \"MessageType\" = 'BPM')");

        migrationBuilder.CreateIndex(
            name: "UX_ArrivalBaggageEvents_Message_Tag",
            schema: "ops",
            table: "ArrivalBaggageEvents",
            columns: new[] { "TextMessageId", "TagNumber", "AirlineCode", "FlightNumber", "FlightDate" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_DepartureBaggageEvents_TagNumber",
            schema: "ops",
            table: "DepartureBaggageEvents",
            column: "TagNumber");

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
            name: "IX_DepartureFlightEvents_Flight",
            schema: "ops",
            table: "DepartureFlightEvents",
            columns: new[] { "AirlineCode", "FlightNumber", "FlightDay", "FlightDate", "Airport", "Id" });

        migrationBuilder.CreateIndex(
            name: "IX_DepartureFlightEvents_Unconsumed",
            schema: "ops",
            table: "DepartureFlightEvents",
            column: "Id",
            filter: "\"IsConsumed\" = false AND \"Applied\" = true");

        migrationBuilder.CreateIndex(
            name: "UX_DepartureFlightEvents_Message",
            schema: "ops",
            table: "DepartureFlightEvents",
            column: "TextMessageId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_ElementErrors_MessageId",
            schema: "ops",
            table: "ElementErrors",
            column: "MessageId");

        migrationBuilder.CreateIndex(
            name: "IX_MessageErrors_MessageId",
            schema: "ops",
            table: "MessageErrors",
            column: "MessageId");

        migrationBuilder.CreateIndex(
            name: "IX_TextMessages_Header_Identifier_Header_SecondaryIdentifier_H~",
            schema: "ops",
            table: "TextMessages",
            columns: new[] { "Header_Identifier", "Header_SecondaryIdentifier", "Header_ChangeOfStatus" });

        migrationBuilder.CreateIndex(
            name: "IX_TextMessages_Pending",
            schema: "ops",
            table: "TextMessages",
            column: "ReceivedAtUtc",
            filter: "\"Status\" = 'NOT_PROCESSED'");

        migrationBuilder.CreateIndex(
            name: "IX_TextMessages_Processing",
            schema: "ops",
            table: "TextMessages",
            column: "ProcessingStartedAt",
            filter: "\"Status\" = 'PROCESSING'");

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
        migrationBuilder.DropTable(
            name: "ArrivalBaggageEvents",
            schema: "ops");

        migrationBuilder.DropTable(
            name: "DepartureBaggageEvents",
            schema: "ops");

        migrationBuilder.DropTable(
            name: "DepartureFlightEvents",
            schema: "ops");

        migrationBuilder.DropTable(
            name: "ElementErrors",
            schema: "ops");

        migrationBuilder.DropTable(
            name: "MessageErrors",
            schema: "ops");

        migrationBuilder.DropTable(
            name: "TextMessages",
            schema: "ops");
    }
}
