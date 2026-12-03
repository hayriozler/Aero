using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Aero.TextMessageParser.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261203113557_InitialCreate : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "messages");

        migrationBuilder.CreateTable(
            name: "TextMessages",
            schema: "messages",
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
                AttemptCount = table.Column<int>(type: "INTEGER", nullable: false, defaultValue: 0)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TextMessageId", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "ElementErrors",
            schema: "messages",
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
                    principalSchema: "messages",
                    principalTable: "TextMessages",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "MessageErrors",
            schema: "messages",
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
                    principalSchema: "messages",
                    principalTable: "TextMessages",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "ParsedMessages",
            schema: "messages",
            columns: table => new
            {
                Id = table.Column<long>(type: "BIGINT", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                TextMessageId = table.Column<long>(type: "BIGINT", nullable: false),
                MessageType = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                AckRequest = table.Column<char>(type: "character(1)", nullable: true),
                SourceIndicator = table.Column<char>(type: "character(1)", nullable: true),
                SourceAirport = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                AirlineCode = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                FlightNumber = table.Column<string>(type: "character varying(6)", maxLength: 6, nullable: false),
                FlightDate = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                Destination = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                AuthorityToLoad = table.Column<bool>(type: "boolean", nullable: true),
                AuthorityToTransport = table.Column<bool>(type: "boolean", nullable: true),
                BagTagStatus = table.Column<bool>(type: "boolean", nullable: true),
                PassengerStatus = table.Column<char>(type: "character(1)", nullable: true),
                PassengerName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                PassengerSequenceNumber = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                PassengerSecurityNumber = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                PassengerClass = table.Column<char>(type: "character(1)", nullable: true),
                PassengerProfileStatus = table.Column<char>(type: "character(1)", nullable: true),
                SeatNumber = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: true),
                WeightIndicator = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                CheckedBagCount = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                CheckedWeight = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                UncheckedWeight = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                WeightUnit = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                BagLength = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                BagWidth = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                BagHeight = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                BaggageTypeCode = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                CreatedAtUtc = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: false),
                IsConsumed = table.Column<bool>(type: "boolean", nullable: false),
                ConsumedAt = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: true)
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
                ParsedMessageId = table.Column<long>(type: "BIGINT", nullable: false),
                BagTag = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false)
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
                ParsedMessageId = table.Column<long>(type: "BIGINT", nullable: false),
                AirlineCode = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                FlightNumber = table.Column<string>(type: "character varying(6)", maxLength: 6, nullable: false),
                FlightDate = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                Destination = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                Class = table.Column<char>(type: "character(1)", nullable: true)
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
            name: "IX_ElementErrors_MessageId",
            schema: "messages",
            table: "ElementErrors",
            column: "MessageId");

        migrationBuilder.CreateIndex(
            name: "IX_MessageErrors_MessageId",
            schema: "messages",
            table: "MessageErrors",
            column: "MessageId");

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

        migrationBuilder.CreateIndex(
            name: "IX_TextMessages_Header_Identifier_Header_SecondaryIdentifier_H~",
            schema: "messages",
            table: "TextMessages",
            columns: new[] { "Header_Identifier", "Header_SecondaryIdentifier", "Header_ChangeOfStatus" });

        migrationBuilder.CreateIndex(
            name: "IX_TextMessages_Pending",
            schema: "messages",
            table: "TextMessages",
            column: "ReceivedAtUtc",
            filter: "\"Status\" = 'NOT_PROCESSED'");

        migrationBuilder.CreateIndex(
            name: "IX_TextMessages_Processing",
            schema: "messages",
            table: "TextMessages",
            column: "ProcessingStartedAt",
            filter: "\"Status\" = 'PROCESSING'");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ElementErrors",
            schema: "messages");

        migrationBuilder.DropTable(
            name: "MessageErrors",
            schema: "messages");

        migrationBuilder.DropTable(
            name: "ParsedBagTags",
            schema: "messages");

        migrationBuilder.DropTable(
            name: "ParsedOnwardFlights",
            schema: "messages");

        migrationBuilder.DropTable(
            name: "ParsedMessages",
            schema: "messages");

        migrationBuilder.DropTable(
            name: "TextMessages",
            schema: "messages");
    }
}
