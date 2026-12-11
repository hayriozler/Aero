using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aero.TextMessageParser.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261211192420_TextMessageProcessingStatus : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTime>(
            name: "ConsumedAt",
            schema: "ops",
            table: "TextMessages",
            type: "TIMESTAMPTZ",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "ProcessingStatus",
            schema: "ops",
            table: "TextMessages",
            type: "character varying(10)",
            maxLength: 10,
            nullable: false,
            defaultValue: "RECEIVED");

        // Backfill. Finished messages (PROCESSED / ERROR): PARSED when they produced events or have no errors, FAILED when they have
        // errors and produced nothing; a legacy copy folded into its first occurrence (hash suffix "#<id>") is DUPLICATE. Messages
        // not finished yet keep the column default RECEIVED. DuplicateCount is not touched.
        migrationBuilder.Sql(@"
UPDATE ops.""TextMessages"" m
SET ""ProcessingStatus"" = CASE
    WHEN m.""TextHash"" LIKE '%#%' THEN 'DUPLICATE'
    WHEN EXISTS (SELECT 1 FROM ops.""DepartureBaggageEvents"" e WHERE e.""TextMessageId"" = m.""Id"")
      OR EXISTS (SELECT 1 FROM ops.""DepartureFlightEvents"" e WHERE e.""TextMessageId"" = m.""Id"")
      OR EXISTS (SELECT 1 FROM ops.""ArrivalBaggageEvents"" e WHERE e.""TextMessageId"" = m.""Id"")
      OR (NOT EXISTS (SELECT 1 FROM ops.""MessageErrors"" x WHERE x.""MessageId"" = m.""Id"")
          AND NOT EXISTS (SELECT 1 FROM ops.""ElementErrors"" x WHERE x.""MessageId"" = m.""Id"")) THEN 'PARSED'
    ELSE 'FAILED' END
WHERE m.""Status"" IN ('PROCESSED', 'ERROR');");

        // ConsumedAt: a parsed message with at least one delivered (applied) event and none left unconsumed is consumed when its
        // last event was; the time is the latest event ConsumedAt.
        migrationBuilder.Sql(@"
UPDATE ops.""TextMessages"" m
SET ""ConsumedAt"" = c.""At""
FROM (
    SELECT ""TextMessageId"", MAX(""ConsumedAt"") AS ""At"", BOOL_AND(""IsConsumed"") AS ""AllConsumed""
    FROM (
        SELECT ""TextMessageId"", ""ConsumedAt"", ""IsConsumed"" FROM ops.""DepartureBaggageEvents"" WHERE ""Applied""
        UNION ALL
        SELECT ""TextMessageId"", ""ConsumedAt"", ""IsConsumed"" FROM ops.""DepartureFlightEvents"" WHERE ""Applied""
        UNION ALL
        SELECT ""TextMessageId"", ""ConsumedAt"", ""IsConsumed"" FROM ops.""ArrivalBaggageEvents"" WHERE ""Applied""
    ) ev
    GROUP BY ""TextMessageId""
) c
WHERE c.""TextMessageId"" = m.""Id"" AND c.""AllConsumed"" AND c.""At"" IS NOT NULL AND m.""ProcessingStatus"" = 'PARSED';");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "ConsumedAt",
            schema: "ops",
            table: "TextMessages");

        migrationBuilder.DropColumn(
            name: "ProcessingStatus",
            schema: "ops",
            table: "TextMessages");
    }
}
