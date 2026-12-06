using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aero.Scanner.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261206192001_FlightCountryTypeAndOpsSchema : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // The flight tables move from the flights schema to ops, and IntDom becomes CountryType (the type of the route, worked
        // out by the flight system from the routing), which is optional: the values already stored are kept.
        migrationBuilder.EnsureSchema(
            name: "ops");

        migrationBuilder.RenameTable(
            name: "DepartureFlights",
            schema: "flights",
            newName: "DepartureFlights",
            newSchema: "ops");

        migrationBuilder.RenameTable(
            name: "DepartureFlightContainers",
            schema: "flights",
            newName: "DepartureFlightContainers",
            newSchema: "ops");

        migrationBuilder.RenameTable(
            name: "ArrivalFlights",
            schema: "flights",
            newName: "ArrivalFlights",
            newSchema: "ops");

        migrationBuilder.RenameTable(
            name: "AirlineHandlingContractFlightNumbers",
            schema: "flights",
            newName: "AirlineHandlingContractFlightNumbers",
            newSchema: "ops");

        migrationBuilder.RenameColumn(
            name: "IntDom",
            schema: "ops",
            table: "DepartureFlights",
            newName: "CountryType");

        migrationBuilder.AlterColumn<string>(
            name: "CountryType",
            schema: "ops",
            table: "DepartureFlights",
            type: "character varying(10)",
            maxLength: 10,
            nullable: true,
            oldClrType: typeof(string),
            oldType: "character varying(1)",
            oldMaxLength: 1);

        migrationBuilder.RenameColumn(
            name: "IntDom",
            schema: "ops",
            table: "ArrivalFlights",
            newName: "CountryType");

        migrationBuilder.AlterColumn<string>(
            name: "CountryType",
            schema: "ops",
            table: "ArrivalFlights",
            type: "character varying(10)",
            maxLength: 10,
            nullable: true,
            oldClrType: typeof(string),
            oldType: "text",
            oldMaxLength: null);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<string>(
            name: "CountryType",
            schema: "ops",
            table: "DepartureFlights",
            type: "character varying(1)",
            maxLength: 1,
            nullable: false,
            defaultValue: "",
            oldClrType: typeof(string),
            oldType: "character varying(10)",
            oldMaxLength: 10,
            oldNullable: true);

        migrationBuilder.RenameColumn(
            name: "CountryType",
            schema: "ops",
            table: "DepartureFlights",
            newName: "IntDom");

        migrationBuilder.AlterColumn<string>(
            name: "CountryType",
            schema: "ops",
            table: "ArrivalFlights",
            type: "text",
            nullable: false,
            defaultValue: "",
            oldClrType: typeof(string),
            oldType: "character varying(10)",
            oldMaxLength: 10,
            oldNullable: true);

        migrationBuilder.RenameColumn(
            name: "CountryType",
            schema: "ops",
            table: "ArrivalFlights",
            newName: "IntDom");

        migrationBuilder.EnsureSchema(
            name: "flights");

        migrationBuilder.RenameTable(
            name: "DepartureFlights",
            schema: "ops",
            newName: "DepartureFlights",
            newSchema: "flights");

        migrationBuilder.RenameTable(
            name: "DepartureFlightContainers",
            schema: "ops",
            newName: "DepartureFlightContainers",
            newSchema: "flights");

        migrationBuilder.RenameTable(
            name: "ArrivalFlights",
            schema: "ops",
            newName: "ArrivalFlights",
            newSchema: "flights");

        migrationBuilder.RenameTable(
            name: "AirlineHandlingContractFlightNumbers",
            schema: "ops",
            newName: "AirlineHandlingContractFlightNumbers",
            newSchema: "flights");
    }
}
