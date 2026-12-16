using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aero.Flight.Migrations.Migrations;

/// <summary>
/// The exchanges Flight publishes to were renamed. An outbox row carries the name of its exchange, so the rows that are not
/// published yet move to the new name; published rows stay as they were sent.
/// </summary>
public partial class _20261216175828_RenameOutboxExchanges : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) => Rename(migrationBuilder,
        ("aeroflight.flights", "aeroflight.events"), ("aeroflight.metadata", "aeroflight.metadata-events"));

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) => Rename(migrationBuilder,
        ("aeroflight.events", "aeroflight.flights"), ("aeroflight.metadata-events", "aeroflight.metadata"));

    private static void Rename(MigrationBuilder migrationBuilder, params (string From, string To)[] exchanges)
    {
        foreach (var (from, to) in exchanges)
            migrationBuilder.Sql($"""
                UPDATE ops."OutboxMessage" SET "Exchange" = '{to}' WHERE "PublishedAt" IS NULL AND "Exchange" = '{from}';
                """);
    }
}
