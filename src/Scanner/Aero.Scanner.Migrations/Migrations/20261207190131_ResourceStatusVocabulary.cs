using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aero.Scanner.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261207190131_ResourceStatusVocabulary : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<string>(
            name: "TargetResourceStatus",
            schema: "references",
            table: "ResourceMaps",
            type: "character varying(10)",
            maxLength: 10,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "character varying(1)",
            oldMaxLength: 1);

        migrationBuilder.AlterColumn<string>(
            name: "GateStatus",
            schema: "ops",
            table: "DepartureFlights",
            type: "character varying(10)",
            maxLength: 10,
            nullable: true,
            oldClrType: typeof(string),
            oldType: "character varying(1)",
            oldMaxLength: 1,
            oldNullable: true);

        migrationBuilder.AlterColumn<string>(
            name: "CheckInStatus",
            schema: "ops",
            table: "DepartureFlights",
            type: "character varying(10)",
            maxLength: 10,
            nullable: true,
            oldClrType: typeof(string),
            oldType: "character varying(1)",
            oldMaxLength: 1,
            oldNullable: true);

        // The single letters used so far become the shared vocabulary (OPEN, CLOSED, UNKNOWN, IGNORE).
        migrationBuilder.Sql("""
            UPDATE "references"."ResourceMaps"
            SET "TargetResourceStatus" = CASE UPPER("TargetResourceStatus")
                WHEN 'O' THEN 'OPEN' WHEN 'C' THEN 'CLOSED' ELSE 'UNKNOWN' END
            WHERE LENGTH("TargetResourceStatus") = 1;
            """);
        migrationBuilder.Sql("""
            UPDATE ops."DepartureFlights"
            SET "GateStatus" = CASE UPPER("GateStatus") WHEN 'O' THEN 'OPEN' WHEN 'C' THEN 'CLOSED' ELSE 'UNKNOWN' END
            WHERE LENGTH("GateStatus") = 1;
            UPDATE ops."DepartureFlights"
            SET "CheckInStatus" = CASE UPPER("CheckInStatus") WHEN 'O' THEN 'OPEN' WHEN 'C' THEN 'CLOSED' ELSE 'UNKNOWN' END
            WHERE LENGTH("CheckInStatus") = 1;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<string>(
            name: "TargetResourceStatus",
            schema: "references",
            table: "ResourceMaps",
            type: "character varying(1)",
            maxLength: 1,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "character varying(10)",
            oldMaxLength: 10);

        migrationBuilder.AlterColumn<string>(
            name: "GateStatus",
            schema: "ops",
            table: "DepartureFlights",
            type: "character varying(1)",
            maxLength: 1,
            nullable: true,
            oldClrType: typeof(string),
            oldType: "character varying(10)",
            oldMaxLength: 10,
            oldNullable: true);

        migrationBuilder.AlterColumn<string>(
            name: "CheckInStatus",
            schema: "ops",
            table: "DepartureFlights",
            type: "character varying(1)",
            maxLength: 1,
            nullable: true,
            oldClrType: typeof(string),
            oldType: "character varying(10)",
            oldMaxLength: 10,
            oldNullable: true);
    }
}
