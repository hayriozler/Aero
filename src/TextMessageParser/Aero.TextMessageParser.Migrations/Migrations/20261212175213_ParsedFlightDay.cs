using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aero.TextMessageParser.Migrations.Migrations;

/// <summary>
/// The full flight date: a FlightDay column next to every ddMMM FlightDate, filled by <see cref="FlightDaySql"/>, and unique
/// indexes that tell the years apart. Run it while the parser is stopped: rows the previous version writes afterwards have no FlightDay.
/// </summary>
public partial class _20261212175213_ParsedFlightDay : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "UX_ParsedDepartureFlights_Flight",
            schema: "ops",
            table: "ParsedDepartureFlights");

        migrationBuilder.DropIndex(
            name: "UX_ParsedDepartureBaggages_Tag_Flight",
            schema: "ops",
            table: "ParsedDepartureBaggages");

        migrationBuilder.DropIndex(
            name: "UX_ParsedArrivalBaggages_Tag_Flight",
            schema: "ops",
            table: "ParsedArrivalBaggages");

        migrationBuilder.AddColumn<DateOnly>(
            name: "FlightDay",
            schema: "ops",
            table: "ParsedPassengers",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "FlightDay",
            schema: "ops",
            table: "ParsedDepartureFlights",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "FlightDay",
            schema: "ops",
            table: "ParsedDepartureBaggages",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "FlightDay",
            schema: "ops",
            table: "ParsedDepartureBaggageOnwards",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "FlightDay",
            schema: "ops",
            table: "ParsedArrivalBaggages",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "FlightDay",
            schema: "ops",
            table: "DepartureFlightEvents",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "FlightDay",
            schema: "ops",
            table: "DepartureBaggageEvents",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "FlightDay",
            schema: "ops",
            table: "ArrivalBaggageEvents",
            type: "date",
            nullable: true);

        foreach (var sql in FlightDaySql.Backfill)
            migrationBuilder.Sql(sql);

        migrationBuilder.CreateIndex(
            name: "UX_ParsedDepartureFlights_Flight",
            schema: "ops",
            table: "ParsedDepartureFlights",
            columns: new[] { "AirlineCode", "FlightNumber", "FlightDay", "FlightDate", "Airport" },
            unique: true)
            .Annotation("Npgsql:NullsDistinct", false);

        migrationBuilder.CreateIndex(
            name: "UX_ParsedDepartureBaggages_Tag_Flight",
            schema: "ops",
            table: "ParsedDepartureBaggages",
            columns: new[] { "TagNumber", "AirlineCode", "FlightNumber", "FlightDay", "FlightDate" },
            unique: true)
            .Annotation("Npgsql:NullsDistinct", false);

        migrationBuilder.CreateIndex(
            name: "UX_ParsedArrivalBaggages_Tag_Flight",
            schema: "ops",
            table: "ParsedArrivalBaggages",
            columns: new[] { "TagNumber", "AirlineCode", "FlightNumber", "FlightDay", "FlightDate" },
            unique: true)
            .Annotation("Npgsql:NullsDistinct", false);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(FlightDaySql.RestorePassengerKeys);

        migrationBuilder.DropIndex(
            name: "UX_ParsedDepartureFlights_Flight",
            schema: "ops",
            table: "ParsedDepartureFlights");

        migrationBuilder.DropIndex(
            name: "UX_ParsedDepartureBaggages_Tag_Flight",
            schema: "ops",
            table: "ParsedDepartureBaggages");

        migrationBuilder.DropIndex(
            name: "UX_ParsedArrivalBaggages_Tag_Flight",
            schema: "ops",
            table: "ParsedArrivalBaggages");

        migrationBuilder.DropColumn(
            name: "FlightDay",
            schema: "ops",
            table: "ParsedPassengers");

        migrationBuilder.DropColumn(
            name: "FlightDay",
            schema: "ops",
            table: "ParsedDepartureFlights");

        migrationBuilder.DropColumn(
            name: "FlightDay",
            schema: "ops",
            table: "ParsedDepartureBaggages");

        migrationBuilder.DropColumn(
            name: "FlightDay",
            schema: "ops",
            table: "ParsedDepartureBaggageOnwards");

        migrationBuilder.DropColumn(
            name: "FlightDay",
            schema: "ops",
            table: "ParsedArrivalBaggages");

        migrationBuilder.DropColumn(
            name: "FlightDay",
            schema: "ops",
            table: "DepartureFlightEvents");

        migrationBuilder.DropColumn(
            name: "FlightDay",
            schema: "ops",
            table: "DepartureBaggageEvents");

        migrationBuilder.DropColumn(
            name: "FlightDay",
            schema: "ops",
            table: "ArrivalBaggageEvents");

        migrationBuilder.CreateIndex(
            name: "UX_ParsedDepartureFlights_Flight",
            schema: "ops",
            table: "ParsedDepartureFlights",
            columns: new[] { "AirlineCode", "FlightNumber", "FlightDate", "Airport" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "UX_ParsedDepartureBaggages_Tag_Flight",
            schema: "ops",
            table: "ParsedDepartureBaggages",
            columns: new[] { "TagNumber", "AirlineCode", "FlightNumber", "FlightDate" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "UX_ParsedArrivalBaggages_Tag_Flight",
            schema: "ops",
            table: "ParsedArrivalBaggages",
            columns: new[] { "TagNumber", "AirlineCode", "FlightNumber", "FlightDate" },
            unique: true);
    }
}
