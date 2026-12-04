using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aero.Flight.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261204110410_AddResourceAuditCode : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "ResourceCode",
            schema: "audits",
            table: "OpsFlightParkPositionAudit",
            type: "text",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "ResourceCode",
            schema: "audits",
            table: "OpsDepartureGateAudit",
            type: "text",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "ResourceCode",
            schema: "audits",
            table: "OpsDepartureBeltAudit",
            type: "text",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "ResourceCode",
            schema: "audits",
            table: "OpsCounterAudit",
            type: "text",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "ResourceCode",
            schema: "audits",
            table: "OpsArrivalGateAudit",
            type: "text",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "ResourceCode",
            schema: "audits",
            table: "OpsArrivalBeltAudit",
            type: "text",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "ResourceCode",
            schema: "audits",
            table: "OpsFlightParkPositionAudit");

        migrationBuilder.DropColumn(
            name: "ResourceCode",
            schema: "audits",
            table: "OpsDepartureGateAudit");

        migrationBuilder.DropColumn(
            name: "ResourceCode",
            schema: "audits",
            table: "OpsDepartureBeltAudit");

        migrationBuilder.DropColumn(
            name: "ResourceCode",
            schema: "audits",
            table: "OpsCounterAudit");

        migrationBuilder.DropColumn(
            name: "ResourceCode",
            schema: "audits",
            table: "OpsArrivalGateAudit");

        migrationBuilder.DropColumn(
            name: "ResourceCode",
            schema: "audits",
            table: "OpsArrivalBeltAudit");
    }
}
