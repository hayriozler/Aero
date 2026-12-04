using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aero.Flight.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261204111457_AddAuditLookupIndexes : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<string>(
            name: "ResourceCode",
            schema: "audits",
            table: "OpsFlightParkPositionAudit",
            type: "character varying(20)",
            maxLength: 20,
            nullable: true,
            oldClrType: typeof(string),
            oldType: "text",
            oldNullable: true);

        migrationBuilder.AlterColumn<string>(
            name: "ResourceCode",
            schema: "audits",
            table: "OpsDepartureGateAudit",
            type: "character varying(20)",
            maxLength: 20,
            nullable: true,
            oldClrType: typeof(string),
            oldType: "text",
            oldNullable: true);

        migrationBuilder.AlterColumn<string>(
            name: "ResourceCode",
            schema: "audits",
            table: "OpsDepartureBeltAudit",
            type: "character varying(20)",
            maxLength: 20,
            nullable: true,
            oldClrType: typeof(string),
            oldType: "text",
            oldNullable: true);

        migrationBuilder.AlterColumn<string>(
            name: "ResourceCode",
            schema: "audits",
            table: "OpsCounterAudit",
            type: "character varying(20)",
            maxLength: 20,
            nullable: true,
            oldClrType: typeof(string),
            oldType: "text",
            oldNullable: true);

        migrationBuilder.AlterColumn<string>(
            name: "ResourceCode",
            schema: "audits",
            table: "OpsArrivalGateAudit",
            type: "character varying(20)",
            maxLength: 20,
            nullable: true,
            oldClrType: typeof(string),
            oldType: "text",
            oldNullable: true);

        migrationBuilder.AlterColumn<string>(
            name: "ResourceCode",
            schema: "audits",
            table: "OpsArrivalBeltAudit",
            type: "character varying(20)",
            maxLength: 20,
            nullable: true,
            oldClrType: typeof(string),
            oldType: "text",
            oldNullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_OpsFlightParkPositionAudit_FlightId",
            schema: "audits",
            table: "OpsFlightParkPositionAudit",
            column: "FlightId");

        migrationBuilder.CreateIndex(
            name: "IX_OpsDepartureGateAudit_FlightId",
            schema: "audits",
            table: "OpsDepartureGateAudit",
            column: "FlightId");

        migrationBuilder.CreateIndex(
            name: "IX_OpsDepartureBeltAudit_FlightId",
            schema: "audits",
            table: "OpsDepartureBeltAudit",
            column: "FlightId");

        migrationBuilder.CreateIndex(
            name: "IX_OpsCounterAudit_FlightId",
            schema: "audits",
            table: "OpsCounterAudit",
            column: "FlightId");

        migrationBuilder.CreateIndex(
            name: "IX_OpsArrivalGateAudit_FlightId",
            schema: "audits",
            table: "OpsArrivalGateAudit",
            column: "FlightId");

        migrationBuilder.CreateIndex(
            name: "IX_OpsArrivalBeltAudit_FlightId",
            schema: "audits",
            table: "OpsArrivalBeltAudit",
            column: "FlightId");

        migrationBuilder.CreateIndex(
            name: "IX_DepartureFlightAudit_PrimaryKey",
            schema: "audits",
            table: "DepartureFlightAudit",
            column: "PrimaryKey");

        migrationBuilder.CreateIndex(
            name: "IX_ArrivalFlightAudit_PrimaryKey",
            schema: "audits",
            table: "ArrivalFlightAudit",
            column: "PrimaryKey");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_OpsFlightParkPositionAudit_FlightId",
            schema: "audits",
            table: "OpsFlightParkPositionAudit");

        migrationBuilder.DropIndex(
            name: "IX_OpsDepartureGateAudit_FlightId",
            schema: "audits",
            table: "OpsDepartureGateAudit");

        migrationBuilder.DropIndex(
            name: "IX_OpsDepartureBeltAudit_FlightId",
            schema: "audits",
            table: "OpsDepartureBeltAudit");

        migrationBuilder.DropIndex(
            name: "IX_OpsCounterAudit_FlightId",
            schema: "audits",
            table: "OpsCounterAudit");

        migrationBuilder.DropIndex(
            name: "IX_OpsArrivalGateAudit_FlightId",
            schema: "audits",
            table: "OpsArrivalGateAudit");

        migrationBuilder.DropIndex(
            name: "IX_OpsArrivalBeltAudit_FlightId",
            schema: "audits",
            table: "OpsArrivalBeltAudit");

        migrationBuilder.DropIndex(
            name: "IX_DepartureFlightAudit_PrimaryKey",
            schema: "audits",
            table: "DepartureFlightAudit");

        migrationBuilder.DropIndex(
            name: "IX_ArrivalFlightAudit_PrimaryKey",
            schema: "audits",
            table: "ArrivalFlightAudit");

        migrationBuilder.AlterColumn<string>(
            name: "ResourceCode",
            schema: "audits",
            table: "OpsFlightParkPositionAudit",
            type: "text",
            nullable: true,
            oldClrType: typeof(string),
            oldType: "character varying(20)",
            oldMaxLength: 20,
            oldNullable: true);

        migrationBuilder.AlterColumn<string>(
            name: "ResourceCode",
            schema: "audits",
            table: "OpsDepartureGateAudit",
            type: "text",
            nullable: true,
            oldClrType: typeof(string),
            oldType: "character varying(20)",
            oldMaxLength: 20,
            oldNullable: true);

        migrationBuilder.AlterColumn<string>(
            name: "ResourceCode",
            schema: "audits",
            table: "OpsDepartureBeltAudit",
            type: "text",
            nullable: true,
            oldClrType: typeof(string),
            oldType: "character varying(20)",
            oldMaxLength: 20,
            oldNullable: true);

        migrationBuilder.AlterColumn<string>(
            name: "ResourceCode",
            schema: "audits",
            table: "OpsCounterAudit",
            type: "text",
            nullable: true,
            oldClrType: typeof(string),
            oldType: "character varying(20)",
            oldMaxLength: 20,
            oldNullable: true);

        migrationBuilder.AlterColumn<string>(
            name: "ResourceCode",
            schema: "audits",
            table: "OpsArrivalGateAudit",
            type: "text",
            nullable: true,
            oldClrType: typeof(string),
            oldType: "character varying(20)",
            oldMaxLength: 20,
            oldNullable: true);

        migrationBuilder.AlterColumn<string>(
            name: "ResourceCode",
            schema: "audits",
            table: "OpsArrivalBeltAudit",
            type: "text",
            nullable: true,
            oldClrType: typeof(string),
            oldType: "character varying(20)",
            oldMaxLength: 20,
            oldNullable: true);
    }
}
