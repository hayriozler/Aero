using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aero.Scanner.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261212180257_FlightLocalDate : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateOnly>(
            name: "FlightLocalDate",
            schema: "ops",
            table: "DepartureFlights",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "FlightLocalDate",
            schema: "ops",
            table: "ArrivalFlights",
            type: "date",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_DepartureFlights_AirlineCode_FlightNumber_FlightLocalDate",
            schema: "ops",
            table: "DepartureFlights",
            columns: new[] { "AirlineCode", "FlightNumber", "FlightLocalDate" });

        migrationBuilder.CreateIndex(
            name: "IX_ArrivalFlights_AirlineCode_FlightNumber_FlightLocalDate",
            schema: "ops",
            table: "ArrivalFlights",
            columns: new[] { "AirlineCode", "FlightNumber", "FlightLocalDate" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_DepartureFlights_AirlineCode_FlightNumber_FlightLocalDate",
            schema: "ops",
            table: "DepartureFlights");

        migrationBuilder.DropIndex(
            name: "IX_ArrivalFlights_AirlineCode_FlightNumber_FlightLocalDate",
            schema: "ops",
            table: "ArrivalFlights");

        migrationBuilder.DropColumn(
            name: "FlightLocalDate",
            schema: "ops",
            table: "DepartureFlights");

        migrationBuilder.DropColumn(
            name: "FlightLocalDate",
            schema: "ops",
            table: "ArrivalFlights");
    }
}
