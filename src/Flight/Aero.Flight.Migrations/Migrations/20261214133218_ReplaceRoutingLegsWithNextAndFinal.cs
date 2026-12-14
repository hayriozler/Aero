using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aero.Flight.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261214133218_ReplaceRoutingLegsWithNextAndFinal : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "NextAirportCode",
            schema: "ops",
            table: "SeasonalFlightScheduleDepartureFlight",
            type: "character varying(4)",
            maxLength: 4,
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "PreviousAirportCode",
            schema: "ops",
            table: "SeasonalFlightScheduleArrivalFlight",
            type: "character varying(4)",
            maxLength: 4,
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "DestinationAirportCode",
            schema: "ops",
            table: "DepartureFlight",
            type: "character varying(4)",
            maxLength: 4,
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "NextAirportCode",
            schema: "ops",
            table: "DepartureFlight",
            type: "character varying(4)",
            maxLength: 4,
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "OriginAirportCode",
            schema: "ops",
            table: "ArrivalFlight",
            type: "character varying(4)",
            maxLength: 4,
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "PreviousAirportCode",
            schema: "ops",
            table: "ArrivalFlight",
            type: "character varying(4)",
            maxLength: 4,
            nullable: false,
            defaultValue: "");

        // Leg 0 becomes the origin / destination, the first later leg the previous / next stop.
        CopyFlightLegs(migrationBuilder, "ArrivalFlight", "ArrivalRouting", "OriginAirportCode", "PreviousAirportCode");
        CopyFlightLegs(migrationBuilder, "DepartureFlight", "DepartureRouting", "DestinationAirportCode", "NextAirportCode");
        CopyScheduleLegs(migrationBuilder, "SeasonalFlightScheduleArrivalFlight", "OriginAirportCode", "PreviousAirportCode");
        CopyScheduleLegs(migrationBuilder, "SeasonalFlightScheduleDepartureFlight", "DestinationAirportCode", "NextAirportCode");

        migrationBuilder.DropTable(
            name: "ArrivalRouting",
            schema: "ops");

        migrationBuilder.DropTable(
            name: "DepartureRouting",
            schema: "ops");

        migrationBuilder.DropTable(
            name: "SeasonalFlightScheduleArrivalFlightRouting",
            schema: "ops");

        migrationBuilder.DropTable(
            name: "SeasonalFlightScheduleDepartureFlightRouting",
            schema: "ops");

        migrationBuilder.DropSequence(
            name: "DepartureRoutingSequence");

        migrationBuilder.DropSequence(
            name: "SeasonalFlightScheduleDepartureFlightRoutingSequence");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateSequence(
            name: "DepartureRoutingSequence");

        migrationBuilder.CreateSequence(
            name: "SeasonalFlightScheduleDepartureFlightRoutingSequence");

        migrationBuilder.CreateTable(
            name: "ArrivalRouting",
            schema: "ops",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false, defaultValueSql: "nextval('\"DepartureRoutingSequence\"')"),
                Code = table.Column<string>(type: "text", nullable: false),
                FlightId = table.Column<long>(type: "bigint", nullable: false),
                LegNumber = table.Column<int>(type: "integer", nullable: false),
                OffBlock = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                OnBlock = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                Sta = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                Std = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ArrivalRouting", x => x.Id);
                table.ForeignKey(
                    name: "FK_ArrivalRouting_ArrivalFlight_FlightId",
                    column: x => x.FlightId,
                    principalSchema: "ops",
                    principalTable: "ArrivalFlight",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "DepartureRouting",
            schema: "ops",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false, defaultValueSql: "nextval('\"DepartureRoutingSequence\"')"),
                Code = table.Column<string>(type: "text", nullable: false),
                FlightId = table.Column<long>(type: "bigint", nullable: false),
                LegNumber = table.Column<int>(type: "integer", nullable: false),
                OffBlock = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                OnBlock = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                Sta = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                Std = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_DepartureRouting", x => x.Id);
                table.ForeignKey(
                    name: "FK_DepartureRouting_DepartureFlight_FlightId",
                    column: x => x.FlightId,
                    principalSchema: "ops",
                    principalTable: "DepartureFlight",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "SeasonalFlightScheduleArrivalFlightRouting",
            schema: "ops",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false, defaultValueSql: "nextval('\"SeasonalFlightScheduleDepartureFlightRoutingSequence\"')"),
                SeasonalFlightScheduleFlightId = table.Column<int>(type: "integer", nullable: false),
                AirportCode = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                CreatedBy = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                DirectionCode = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                LegNumber = table.Column<int>(type: "integer", nullable: false),
                Sta = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                Std = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                UpdatedBy = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SeasonalFlightScheduleArrivalFlightRouting", x => x.Id);
                table.ForeignKey(
                    name: "FK_SeasonalFlightScheduleArrivalFlightRouting_SeasonalFlightSc~",
                    column: x => x.SeasonalFlightScheduleFlightId,
                    principalSchema: "ops",
                    principalTable: "SeasonalFlightScheduleArrivalFlight",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "SeasonalFlightScheduleDepartureFlightRouting",
            schema: "ops",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false, defaultValueSql: "nextval('\"SeasonalFlightScheduleDepartureFlightRoutingSequence\"')"),
                SeasonalFlightScheduleFlightId = table.Column<int>(type: "integer", nullable: false),
                AirportCode = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                CreatedBy = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                DirectionCode = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                LegNumber = table.Column<int>(type: "integer", nullable: false),
                Sta = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                Std = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                UpdatedBy = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SeasonalFlightScheduleDepartureFlightRouting", x => x.Id);
                table.ForeignKey(
                    name: "FK_SeasonalFlightScheduleDepartureFlightRouting_SeasonalFlight~",
                    column: x => x.SeasonalFlightScheduleFlightId,
                    principalSchema: "ops",
                    principalTable: "SeasonalFlightScheduleDepartureFlight",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ArrivalRouting_FlightId",
            schema: "ops",
            table: "ArrivalRouting",
            column: "FlightId");

        migrationBuilder.CreateIndex(
            name: "IX_DepartureRouting_FlightId",
            schema: "ops",
            table: "DepartureRouting",
            column: "FlightId");

        migrationBuilder.CreateIndex(
            name: "IX_SeasonalFlightScheduleArrivalFlightRouting_SeasonalFlightSc~",
            schema: "ops",
            table: "SeasonalFlightScheduleArrivalFlightRouting",
            column: "SeasonalFlightScheduleFlightId");

        migrationBuilder.CreateIndex(
            name: "IX_SeasonalFlightScheduleDepartureFlightRouting_SeasonalFlight~",
            schema: "ops",
            table: "SeasonalFlightScheduleDepartureFlightRouting",
            column: "SeasonalFlightScheduleFlightId");

        RestoreFlightLegs(migrationBuilder, "ArrivalFlight", "ArrivalRouting", "OriginAirportCode", "PreviousAirportCode");
        RestoreFlightLegs(migrationBuilder, "DepartureFlight", "DepartureRouting", "DestinationAirportCode", "NextAirportCode");
        RestoreScheduleLegs(migrationBuilder, "SeasonalFlightScheduleArrivalFlight", "OriginAirportCode", "PreviousAirportCode");
        RestoreScheduleLegs(migrationBuilder, "SeasonalFlightScheduleDepartureFlight", "DestinationAirportCode", "NextAirportCode");

        migrationBuilder.DropColumn(
            name: "NextAirportCode",
            schema: "ops",
            table: "SeasonalFlightScheduleDepartureFlight");

        migrationBuilder.DropColumn(
            name: "PreviousAirportCode",
            schema: "ops",
            table: "SeasonalFlightScheduleArrivalFlight");

        migrationBuilder.DropColumn(
            name: "DestinationAirportCode",
            schema: "ops",
            table: "DepartureFlight");

        migrationBuilder.DropColumn(
            name: "NextAirportCode",
            schema: "ops",
            table: "DepartureFlight");

        migrationBuilder.DropColumn(
            name: "OriginAirportCode",
            schema: "ops",
            table: "ArrivalFlight");

        migrationBuilder.DropColumn(
            name: "PreviousAirportCode",
            schema: "ops",
            table: "ArrivalFlight");
    }

    private static void CopyFlightLegs(MigrationBuilder migrationBuilder, string flights, string legs, string endColumn, string stopColumn) =>
        migrationBuilder.Sql($"""
            UPDATE ops."{flights}" AS f SET "{endColumn}" = COALESCE(
                (SELECT r."Code" FROM ops."{legs}" AS r WHERE r."FlightId" = f."Id" AND r."Code" <> ''
                 ORDER BY (r."LegNumber" <> 0), r."LegNumber" DESC, r."Id" LIMIT 1), '');

            UPDATE ops."{flights}" AS f SET "{stopColumn}" = COALESCE(
                (SELECT r."Code" FROM ops."{legs}" AS r WHERE r."FlightId" = f."Id" AND r."LegNumber" > 0 AND r."Code" <> ''
                 ORDER BY r."LegNumber", r."Id" LIMIT 1), f."{endColumn}");
            """);

    // A schedule already has its origin / destination column; its legs hold only the stops.
    private static void CopyScheduleLegs(MigrationBuilder migrationBuilder, string flights, string endColumn, string stopColumn) =>
        migrationBuilder.Sql($"""
            UPDATE ops."{flights}" AS f SET "{stopColumn}" = COALESCE(
                (SELECT r."AirportCode" FROM ops."{flights}Routing" AS r
                 WHERE r."SeasonalFlightScheduleFlightId" = f."Id" AND r."AirportCode" <> ''
                 ORDER BY r."LegNumber", r."Id" LIMIT 1), f."{endColumn}");
            """);

    private static void RestoreFlightLegs(MigrationBuilder migrationBuilder, string flights, string legs, string endColumn, string stopColumn) =>
        migrationBuilder.Sql($"""
            INSERT INTO ops."{legs}" ("FlightId", "Code", "LegNumber")
            SELECT "Id", "{endColumn}", 0 FROM ops."{flights}" WHERE "{endColumn}" <> '';

            INSERT INTO ops."{legs}" ("FlightId", "Code", "LegNumber")
            SELECT "Id", "{stopColumn}", 1 FROM ops."{flights}" WHERE "{stopColumn}" NOT IN ('', "{endColumn}");
            """);

    private static void RestoreScheduleLegs(MigrationBuilder migrationBuilder, string flights, string endColumn, string stopColumn) =>
        migrationBuilder.Sql($"""
            INSERT INTO ops."{flights}Routing" ("SeasonalFlightScheduleFlightId", "AirportCode", "LegNumber", "DirectionCode", "CreatedAt", "CreatedBy")
            SELECT "Id", "{stopColumn}", 1, '', now(), 'migration' FROM ops."{flights}" WHERE "{stopColumn}" NOT IN ('', "{endColumn}");
            """);
}
