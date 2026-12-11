using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Aero.TextMessageParser.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261211190127_ParsedFlightDestinations : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "FinalDestination",
            schema: "ops",
            table: "ParsedFlights",
            type: "character varying(3)",
            maxLength: 3,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "NextDestination",
            schema: "ops",
            table: "ParsedFlights",
            type: "character varying(3)",
            maxLength: 3,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "Destination",
            schema: "ops",
            table: "FlightEvents",
            type: "character varying(3)",
            maxLength: 3,
            nullable: true);

        migrationBuilder.CreateTable(
            name: "ParsedFlightDestinations",
            schema: "ops",
            columns: table => new
            {
                Id = table.Column<long>(type: "BIGINT", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                ParsedFlightId = table.Column<long>(type: "BIGINT", nullable: false),
                Airport = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                Sequence = table.Column<int>(type: "integer", nullable: false),
                TextMessageId = table.Column<long>(type: "BIGINT", nullable: false),
                CreatedAtUtc = table.Column<DateTime>(type: "TIMESTAMPTZ", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ParsedFlightDestinationId", x => x.Id);
                table.ForeignKey(
                    name: "FK_ParsedFlightDestinations_ParsedFlights_ParsedFlightId",
                    column: x => x.ParsedFlightId,
                    principalSchema: "ops",
                    principalTable: "ParsedFlights",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "UX_ParsedFlightDestinations_Flight_Airport",
            schema: "ops",
            table: "ParsedFlightDestinations",
            columns: new[] { "ParsedFlightId", "Airport" },
            unique: true);

        // Backfill from the stored message text (.F/<airline+number>/<date>/<destination>), so flights already known get their
        // destinations. Additive and repeatable: nothing is dropped or rewritten, rows that cannot be read stay null.
        migrationBuilder.Sql(@"
            UPDATE ops.""FlightEvents"" e
            SET ""Destination"" = substring(m.""Message"" from '\.F/[A-Z0-9]{3,8}/[0-9]{2}[A-Z]{3}/([A-Z]{3})')
            FROM ops.""TextMessages"" m
            WHERE m.""Id"" = e.""TextMessageId"" AND e.""Destination"" IS NULL AND e.""ParsedFlightId"" IS NOT NULL;

            INSERT INTO ops.""ParsedFlightDestinations"" (""ParsedFlightId"", ""Airport"", ""Sequence"", ""TextMessageId"", ""CreatedAtUtc"")
            SELECT ""ParsedFlightId"", ""Destination"", ROW_NUMBER() OVER (PARTITION BY ""ParsedFlightId"" ORDER BY ""FirstEventId""), ""FirstMessageId"", now()
            FROM (
                SELECT e.""ParsedFlightId"", e.""Destination"", MIN(e.""Id"") AS ""FirstEventId"", MIN(e.""TextMessageId"") AS ""FirstMessageId""
                FROM ops.""FlightEvents"" e
                WHERE e.""ParsedFlightId"" IS NOT NULL AND e.""Destination"" IS NOT NULL
                GROUP BY e.""ParsedFlightId"", e.""Destination""
            ) d
            ON CONFLICT (""ParsedFlightId"", ""Airport"") DO NOTHING;

            UPDATE ops.""ParsedFlights"" f
            SET ""NextDestination"" = (SELECT d.""Airport"" FROM ops.""ParsedFlightDestinations"" d WHERE d.""ParsedFlightId"" = f.""Id"" ORDER BY d.""Sequence"" LIMIT 1),
                ""FinalDestination"" = (SELECT d.""Airport"" FROM ops.""ParsedFlightDestinations"" d WHERE d.""ParsedFlightId"" = f.""Id"" ORDER BY d.""Sequence"" DESC LIMIT 1)
            WHERE f.""NextDestination"" IS NULL AND EXISTS (SELECT 1 FROM ops.""ParsedFlightDestinations"" d WHERE d.""ParsedFlightId"" = f.""Id"");");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ParsedFlightDestinations",
            schema: "ops");

        migrationBuilder.DropColumn(
            name: "Destination",
            schema: "ops",
            table: "FlightEvents");

        migrationBuilder.DropColumn(
            name: "FinalDestination",
            schema: "ops",
            table: "ParsedFlights");

        migrationBuilder.DropColumn(
            name: "NextDestination",
            schema: "ops",
            table: "ParsedFlights");
    }
}
