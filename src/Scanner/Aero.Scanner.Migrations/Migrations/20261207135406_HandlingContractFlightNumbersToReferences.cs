using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aero.Scanner.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261207135406_HandlingContractFlightNumbersToReferences : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.RenameTable(
            name: "AirlineHandlingContractFlightNumbers",
            schema: "ops",
            newName: "AirlineHandlingContractFlightNumbers",
            newSchema: "references");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.RenameTable(
            name: "AirlineHandlingContractFlightNumbers",
            schema: "references",
            newName: "AirlineHandlingContractFlightNumbers",
            newSchema: "ops");
    }
}
