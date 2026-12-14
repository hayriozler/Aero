using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Aero.TextMessageParser.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261214112515_RemoveParsedStateTables : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Existing flight events take the destinations of their flight before the tables go: unpublished events are still sent
        // with them, and the next event of a flight carries them on. This has to run before the drops below.
        migrationBuilder.AddColumn<List<string>>(
            name: "Destinations",
            schema: "ops",
            table: "DepartureFlightEvents",
            type: "text[]",
            nullable: false,
            defaultValueSql: "'{}'");

        migrationBuilder.Sql("""
            UPDATE ops."DepartureFlightEvents" AS e
            SET "Destinations" = ARRAY(
                SELECT d."Airport"::text FROM ops."ParsedDepartureFlightDestinations" AS d
                WHERE d."ParsedDepartureFlightId" = e."ParsedDepartureFlightId"
                ORDER BY d."Sequence")
            WHERE e."ParsedDepartureFlightId" IS NOT NULL;
            """);

        migrationBuilder.DropForeignKey(
            name: "FK_ArrivalBaggageEvents_ParsedArrivalBaggages_ParsedArrivalBag~",
            schema: "ops",
            table: "ArrivalBaggageEvents");

        migrationBuilder.DropForeignKey(
            name: "FK_DepartureBaggageEvents_ParsedDepartureBaggages_ParsedDepart~",
            schema: "ops",
            table: "DepartureBaggageEvents");

        migrationBuilder.DropForeignKey(
            name: "FK_DepartureFlightEvents_ParsedDepartureFlights_ParsedDepartur~",
            schema: "ops",
            table: "DepartureFlightEvents");

        migrationBuilder.DropTable(
            name: "ParsedArrivalBaggages",
            schema: "ops");

        migrationBuilder.DropTable(
            name: "ParsedDepartureBaggageOnwards",
            schema: "ops");

        migrationBuilder.DropTable(
            name: "ParsedDepartureFlightDestinations",
            schema: "ops");

        migrationBuilder.DropTable(
            name: "ParsedDepartureBaggages",
            schema: "ops");

        migrationBuilder.DropTable(
            name: "ParsedDepartureFlights",
            schema: "ops");

        migrationBuilder.DropTable(
            name: "ParsedPassengers",
            schema: "ops");

        migrationBuilder.DropIndex(
            name: "IX_DepartureFlightEvents_ParsedDepartureFlightId",
            schema: "ops",
            table: "DepartureFlightEvents");

        migrationBuilder.DropIndex(
            name: "IX_DepartureBaggageEvents_ParsedDepartureBaggageId",
            schema: "ops",
            table: "DepartureBaggageEvents");

        migrationBuilder.DropIndex(
            name: "IX_ArrivalBaggageEvents_ParsedArrivalBaggageId",
            schema: "ops",
            table: "ArrivalBaggageEvents");

        migrationBuilder.DropColumn(
            name: "ParsedDepartureFlightId",
            schema: "ops",
            table: "DepartureFlightEvents");

        migrationBuilder.DropColumn(
            name: "ParsedDepartureBaggageId",
            schema: "ops",
            table: "DepartureBaggageEvents");

        migrationBuilder.DropColumn(
            name: "ParsedArrivalBaggageId",
            schema: "ops",
            table: "ArrivalBaggageEvents");

        migrationBuilder.CreateIndex(
            name: "IX_DepartureFlightEvents_Flight",
            schema: "ops",
            table: "DepartureFlightEvents",
            columns: new[] { "AirlineCode", "FlightNumber", "FlightDay", "FlightDate", "Airport", "Id" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_DepartureFlightEvents_Flight",
            schema: "ops",
            table: "DepartureFlightEvents");

        migrationBuilder.DropColumn(
            name: "Destinations",
            schema: "ops",
            table: "DepartureFlightEvents");

        migrationBuilder.AddColumn<long>(
            name: "ParsedDepartureFlightId",
            schema: "ops",
            table: "DepartureFlightEvents",
            type: "BIGINT",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "ParsedDepartureBaggageId",
            schema: "ops",
            table: "DepartureBaggageEvents",
            type: "BIGINT",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "ParsedArrivalBaggageId",
            schema: "ops",
            table: "ArrivalBaggageEvents",
            type: "BIGINT",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "ParsedDepartureFlights",
            schema: "ops",
            columns: table => new
            {
                Id = table.Column<long>(type: "BIGINT", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                AirlineCode = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                Airport = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                ClosedAtUtc = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: true),
                CreatedAtUtc = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: false),
                FinalDestination = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                FlightDate = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                FlightDay = table.Column<DateOnly>(type: "date", nullable: true),
                FlightNumber = table.Column<string>(type: "character varying(6)", maxLength: 6, nullable: false),
                LastMessageAtUtc = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: false),
                LastPartNumber = table.Column<int>(type: "integer", nullable: false),
                LastTextMessageId = table.Column<long>(type: "BIGINT", nullable: false),
                NextDestination = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                OpenedAtUtc = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: true),
                State = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                StateChangedAtUtc = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: false),
                UpdatedAtUtc = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ParsedDepartureFlightId", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "ParsedPassengers",
            schema: "ops",
            columns: table => new
            {
                Id = table.Column<long>(type: "BIGINT", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                AirlineCode = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                Class = table.Column<char>(type: "character(1)", nullable: true),
                CreatedAtUtc = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: false),
                FlightDate = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                FlightDay = table.Column<DateOnly>(type: "date", nullable: true),
                FlightNumber = table.Column<string>(type: "character varying(6)", maxLength: 6, nullable: false),
                Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                PassengerKey = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                PnrAddress = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                ProfileStatus = table.Column<char>(type: "character(1)", nullable: true),
                SeatNumber = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: true),
                SecurityNumber = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                SequenceNumber = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                Status = table.Column<char>(type: "character(1)", nullable: true),
                UpdatedAtUtc = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ParsedPassengerId", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "ParsedDepartureFlightDestinations",
            schema: "ops",
            columns: table => new
            {
                Id = table.Column<long>(type: "BIGINT", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                Airport = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                CreatedAtUtc = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: false),
                ParsedDepartureFlightId = table.Column<long>(type: "BIGINT", nullable: false),
                Sequence = table.Column<int>(type: "integer", nullable: false),
                TextMessageId = table.Column<long>(type: "BIGINT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ParsedDepartureFlightDestinationId", x => x.Id);
                table.ForeignKey(
                    name: "FK_ParsedDepartureFlightDestinations_ParsedDepartureFlights_Pa~",
                    column: x => x.ParsedDepartureFlightId,
                    principalSchema: "ops",
                    principalTable: "ParsedDepartureFlights",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "ParsedArrivalBaggages",
            schema: "ops",
            columns: table => new
            {
                Id = table.Column<long>(type: "BIGINT", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                PassengerId = table.Column<long>(type: "BIGINT", nullable: true),
                AirlineCode = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                ArrivalAirport = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                CheckedBagCount = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                CheckedWeight = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                CreatedAtUtc = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: false),
                FlightDate = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                FlightDay = table.Column<DateOnly>(type: "date", nullable: true),
                FlightNumber = table.Column<string>(type: "character varying(6)", maxLength: 6, nullable: false),
                InboundClass = table.Column<char>(type: "character(1)", nullable: true),
                LastMessageAtUtc = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: false),
                LastPartNumber = table.Column<int>(type: "integer", nullable: false),
                LastTextMessageId = table.Column<long>(type: "BIGINT", nullable: false),
                OriginAirport = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                ProcessingData = table.Column<string>(type: "jsonb", nullable: true),
                SourceIndicator = table.Column<char>(type: "character(1)", nullable: true),
                Status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                StatusChangedAtUtc = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: false),
                TagNumber = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                UncheckedWeight = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                UpdatedAtUtc = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: false),
                WeightIndicator = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                WeightUnit = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true)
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
            name: "ParsedDepartureBaggages",
            schema: "ops",
            columns: table => new
            {
                Id = table.Column<long>(type: "BIGINT", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                PassengerId = table.Column<long>(type: "BIGINT", nullable: true),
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
                CreatedAtUtc = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: false),
                Destination = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                FlightDate = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                FlightDay = table.Column<DateOnly>(type: "date", nullable: true),
                FlightNumber = table.Column<string>(type: "character varying(6)", maxLength: 6, nullable: false),
                LastMessageAtUtc = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: false),
                LastPartNumber = table.Column<int>(type: "integer", nullable: false),
                LastTextMessageId = table.Column<long>(type: "BIGINT", nullable: false),
                ProcessingData = table.Column<string>(type: "jsonb", nullable: true),
                SourceAirport = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                SourceIndicator = table.Column<char>(type: "character(1)", nullable: true),
                Status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                StatusChangedAtUtc = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: false),
                TagNumber = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                UncheckedWeight = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                UpdatedAtUtc = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: false),
                WeightIndicator = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                WeightUnit = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ParsedDepartureBaggageId", x => x.Id);
                table.ForeignKey(
                    name: "FK_ParsedDepartureBaggages_ParsedPassengers_PassengerId",
                    column: x => x.PassengerId,
                    principalSchema: "ops",
                    principalTable: "ParsedPassengers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateTable(
            name: "ParsedDepartureBaggageOnwards",
            schema: "ops",
            columns: table => new
            {
                Id = table.Column<long>(type: "BIGINT", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                AirlineCode = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                Class = table.Column<char>(type: "character(1)", nullable: true),
                Destination = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                FlightDate = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                FlightDay = table.Column<DateOnly>(type: "date", nullable: true),
                FlightNumber = table.Column<string>(type: "character varying(6)", maxLength: 6, nullable: false),
                ParsedDepartureBaggageId = table.Column<long>(type: "BIGINT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ParsedDepartureBaggageOnwardId", x => x.Id);
                table.ForeignKey(
                    name: "FK_ParsedDepartureBaggageOnwards_ParsedDepartureBaggages_Parse~",
                    column: x => x.ParsedDepartureBaggageId,
                    principalSchema: "ops",
                    principalTable: "ParsedDepartureBaggages",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_DepartureFlightEvents_ParsedDepartureFlightId",
            schema: "ops",
            table: "DepartureFlightEvents",
            column: "ParsedDepartureFlightId");

        migrationBuilder.CreateIndex(
            name: "IX_DepartureBaggageEvents_ParsedDepartureBaggageId",
            schema: "ops",
            table: "DepartureBaggageEvents",
            column: "ParsedDepartureBaggageId");

        migrationBuilder.CreateIndex(
            name: "IX_ArrivalBaggageEvents_ParsedArrivalBaggageId",
            schema: "ops",
            table: "ArrivalBaggageEvents",
            column: "ParsedArrivalBaggageId");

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
            columns: new[] { "TagNumber", "AirlineCode", "FlightNumber", "FlightDay", "FlightDate" },
            unique: true)
            .Annotation("Npgsql:NullsDistinct", false);

        migrationBuilder.CreateIndex(
            name: "IX_ParsedDepartureBaggageOnwards_ParsedDepartureBaggageId",
            schema: "ops",
            table: "ParsedDepartureBaggageOnwards",
            column: "ParsedDepartureBaggageId");

        migrationBuilder.CreateIndex(
            name: "IX_ParsedDepartureBaggages_AirlineCode_FlightNumber_FlightDate",
            schema: "ops",
            table: "ParsedDepartureBaggages",
            columns: new[] { "AirlineCode", "FlightNumber", "FlightDate" });

        migrationBuilder.CreateIndex(
            name: "IX_ParsedDepartureBaggages_PassengerId",
            schema: "ops",
            table: "ParsedDepartureBaggages",
            column: "PassengerId");

        migrationBuilder.CreateIndex(
            name: "UX_ParsedDepartureBaggages_Tag_Flight",
            schema: "ops",
            table: "ParsedDepartureBaggages",
            columns: new[] { "TagNumber", "AirlineCode", "FlightNumber", "FlightDay", "FlightDate" },
            unique: true)
            .Annotation("Npgsql:NullsDistinct", false);

        migrationBuilder.CreateIndex(
            name: "UX_ParsedDepartureFlightDestinations_Flight_Airport",
            schema: "ops",
            table: "ParsedDepartureFlightDestinations",
            columns: new[] { "ParsedDepartureFlightId", "Airport" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "UX_ParsedDepartureFlights_Flight",
            schema: "ops",
            table: "ParsedDepartureFlights",
            columns: new[] { "AirlineCode", "FlightNumber", "FlightDay", "FlightDate", "Airport" },
            unique: true)
            .Annotation("Npgsql:NullsDistinct", false);

        migrationBuilder.CreateIndex(
            name: "IX_ParsedPassengers_PnrAddress",
            schema: "ops",
            table: "ParsedPassengers",
            column: "PnrAddress");

        migrationBuilder.CreateIndex(
            name: "UX_ParsedPassengers_Key",
            schema: "ops",
            table: "ParsedPassengers",
            column: "PassengerKey",
            unique: true);

        migrationBuilder.AddForeignKey(
            name: "FK_ArrivalBaggageEvents_ParsedArrivalBaggages_ParsedArrivalBag~",
            schema: "ops",
            table: "ArrivalBaggageEvents",
            column: "ParsedArrivalBaggageId",
            principalSchema: "ops",
            principalTable: "ParsedArrivalBaggages",
            principalColumn: "Id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "FK_DepartureBaggageEvents_ParsedDepartureBaggages_ParsedDepart~",
            schema: "ops",
            table: "DepartureBaggageEvents",
            column: "ParsedDepartureBaggageId",
            principalSchema: "ops",
            principalTable: "ParsedDepartureBaggages",
            principalColumn: "Id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "FK_DepartureFlightEvents_ParsedDepartureFlights_ParsedDepartur~",
            schema: "ops",
            table: "DepartureFlightEvents",
            column: "ParsedDepartureFlightId",
            principalSchema: "ops",
            principalTable: "ParsedDepartureFlights",
            principalColumn: "Id",
            onDelete: ReferentialAction.SetNull);
    }
}
