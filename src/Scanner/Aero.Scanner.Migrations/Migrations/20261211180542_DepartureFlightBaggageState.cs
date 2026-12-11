using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aero.Scanner.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261211180542_DepartureFlightBaggageState : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "BaggageState",
            schema: "ops",
            table: "DepartureFlights",
            type: "character varying(10)",
            maxLength: 10,
            nullable: true);

        migrationBuilder.AddColumn<DateTime>(
            name: "BaggageStateAtUtc",
            schema: "ops",
            table: "DepartureFlights",
            type: "timestamp with time zone",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "BaggageState",
            schema: "ops",
            table: "DepartureFlights");

        migrationBuilder.DropColumn(
            name: "BaggageStateAtUtc",
            schema: "ops",
            table: "DepartureFlights");
    }
}
