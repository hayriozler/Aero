using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Aero.Scanner.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261212181433_ArrivalDayOffsets : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ArrivalDayOffsetLog",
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
                table.PrimaryKey("PK_ArrivalDayOffsetLog", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "ArrivalDayOffsets",
            schema: "references",
            columns: table => new
            {
                AirlineCode = table.Column<string>(type: "citext", maxLength: 5, nullable: false),
                FlightNumber = table.Column<string>(type: "citext", maxLength: 7, nullable: false),
                DaysAfterDeparture = table.Column<int>(type: "integer", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                CreatedBy = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                UpdatedBy = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ArrivalDayOffsets", x => new { x.AirlineCode, x.FlightNumber });
            });

        migrationBuilder.CreateIndex(
            name: "IX_ArrivalDayOffsetLog_Action_Timestamp",
            schema: "audits",
            table: "ArrivalDayOffsetLog",
            columns: new[] { "Action", "Timestamp" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ArrivalDayOffsetLog",
            schema: "audits");

        migrationBuilder.DropTable(
            name: "ArrivalDayOffsets",
            schema: "references");
    }
}
