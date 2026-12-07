using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aero.Scanner.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261207134643_BagsToOpsSchema : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.RenameTable(
            name: "DepartureFlightReconciliations",
            schema: "bags",
            newName: "DepartureFlightReconciliations",
            newSchema: "ops");

        migrationBuilder.RenameTable(
            name: "DepartureFlightPassengers",
            schema: "bags",
            newName: "DepartureFlightPassengers",
            newSchema: "ops");

        migrationBuilder.RenameTable(
            name: "DepartureBags",
            schema: "bags",
            newName: "DepartureBags",
            newSchema: "ops");

        migrationBuilder.RenameTable(
            name: "DepartureBagEvents",
            schema: "bags",
            newName: "DepartureBagEvents",
            newSchema: "ops");

        migrationBuilder.RenameTable(
            name: "ArrivalFlightReconciliations",
            schema: "bags",
            newName: "ArrivalFlightReconciliations",
            newSchema: "ops");

        migrationBuilder.RenameTable(
            name: "ArrivalFlightPassengers",
            schema: "bags",
            newName: "ArrivalFlightPassengers",
            newSchema: "ops");

        migrationBuilder.RenameTable(
            name: "ArrivalBags",
            schema: "bags",
            newName: "ArrivalBags",
            newSchema: "ops");

        migrationBuilder.RenameTable(
            name: "ArrivalBagEvents",
            schema: "bags",
            newName: "ArrivalBagEvents",
            newSchema: "ops");

        // No CASCADE: only empty schemas go, so nothing is lost if a table was left behind.
        migrationBuilder.Sql("DROP SCHEMA IF EXISTS bags;");
        migrationBuilder.Sql("DROP SCHEMA IF EXISTS flights;");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "bags");

        migrationBuilder.RenameTable(
            name: "DepartureFlightReconciliations",
            schema: "ops",
            newName: "DepartureFlightReconciliations",
            newSchema: "bags");

        migrationBuilder.RenameTable(
            name: "DepartureFlightPassengers",
            schema: "ops",
            newName: "DepartureFlightPassengers",
            newSchema: "bags");

        migrationBuilder.RenameTable(
            name: "DepartureBags",
            schema: "ops",
            newName: "DepartureBags",
            newSchema: "bags");

        migrationBuilder.RenameTable(
            name: "DepartureBagEvents",
            schema: "ops",
            newName: "DepartureBagEvents",
            newSchema: "bags");

        migrationBuilder.RenameTable(
            name: "ArrivalFlightReconciliations",
            schema: "ops",
            newName: "ArrivalFlightReconciliations",
            newSchema: "bags");

        migrationBuilder.RenameTable(
            name: "ArrivalFlightPassengers",
            schema: "ops",
            newName: "ArrivalFlightPassengers",
            newSchema: "bags");

        migrationBuilder.RenameTable(
            name: "ArrivalBags",
            schema: "ops",
            newName: "ArrivalBags",
            newSchema: "bags");

        migrationBuilder.RenameTable(
            name: "ArrivalBagEvents",
            schema: "ops",
            newName: "ArrivalBagEvents",
            newSchema: "bags");
    }
}
