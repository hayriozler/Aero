using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aero.Flight.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261204105946_RemoveResourceLastCode : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "LastCode",
            schema: "ops",
            table: "ParkPosition");

        migrationBuilder.DropColumn(
            name: "LastCode",
            schema: "ops",
            table: "DepartureGate");

        migrationBuilder.DropColumn(
            name: "LastCode",
            schema: "ops",
            table: "DepartureCounter");

        migrationBuilder.DropColumn(
            name: "LastCode",
            schema: "ops",
            table: "DepartureBelt");

        migrationBuilder.DropColumn(
            name: "LastCode",
            schema: "ops",
            table: "ArrivalGate");

        migrationBuilder.DropColumn(
            name: "LastCode",
            schema: "ops",
            table: "ArrivalBelt");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "LastCode",
            schema: "ops",
            table: "ParkPosition",
            type: "character varying(10)",
            maxLength: 10,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "LastCode",
            schema: "ops",
            table: "DepartureGate",
            type: "character varying(20)",
            maxLength: 20,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "LastCode",
            schema: "ops",
            table: "DepartureCounter",
            type: "character varying(20)",
            maxLength: 20,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "LastCode",
            schema: "ops",
            table: "DepartureBelt",
            type: "character varying(20)",
            maxLength: 20,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "LastCode",
            schema: "ops",
            table: "ArrivalGate",
            type: "character varying(20)",
            maxLength: 20,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "LastCode",
            schema: "ops",
            table: "ArrivalBelt",
            type: "character varying(20)",
            maxLength: 20,
            nullable: true);
    }
}
