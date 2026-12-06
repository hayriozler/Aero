using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Aero.Scanner.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261206184344_FlightStatusMaps : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "FlightStatusMapLog",
            schema: "audits",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                PrimaryKey = table.Column<string>(type: "jsonb", nullable: false),
                Action = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                Snapshot = table.Column<string>(type: "jsonb", nullable: false),
                Timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                CreatedBy = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FlightStatusMapLog", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "FlightStatusMaps",
            schema: "references",
            columns: table => new
            {
                Direction = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                SourceStatus = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                TargetStatus = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FlightStatusMaps", x => new { x.Direction, x.SourceStatus });
            });

        migrationBuilder.CreateIndex(
            name: "IX_FlightStatusMapLog_Action_Timestamp",
            schema: "audits",
            table: "FlightStatusMapLog",
            columns: new[] { "Action", "Timestamp" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "FlightStatusMapLog",
            schema: "audits");

        migrationBuilder.DropTable(
            name: "FlightStatusMaps",
            schema: "references");
    }
}
