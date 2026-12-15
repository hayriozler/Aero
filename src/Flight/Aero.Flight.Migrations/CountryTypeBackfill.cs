using Aero.Flight.Application.OpsFlights;
using Aero.Flight.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Logging;

namespace Aero.Flight.Migrations;

// Fills the country type of flights stored without one, with the same calculation flights use when they are
// created and edited (FlightCountryTypeResolver), before the migration that makes the column required.
public static class CountryTypeBackfill
{
    public const string RequiredMigration = "20261215111126_RequireFlightCountryType";

    private sealed record Route(string Table, string First, string Second);

    private static readonly Route[] _routes =
    [
        new("ArrivalFlight", "OriginAirportCode", "PreviousAirportCode"),
        new("DepartureFlight", "DestinationAirportCode", "NextAirportCode"),
        new("SeasonalFlightScheduleArrivalFlight", "OriginAirportCode", "PreviousAirportCode"),
        new("SeasonalFlightScheduleDepartureFlight", "DestinationAirportCode", "NextAirportCode"),
    ];

    // Brings the database to the migration before the required one, fills the column, and leaves the rest to MigrateAsync.
    public static async Task RunBeforeAsync(AeroFlightDbContext db, ILogger logger, CancellationToken ct)
    {
        if (!(await db.Database.GetPendingMigrationsAsync(ct)).Contains(RequiredMigration))
            return;

        var migrations = db.Database.GetMigrations().ToList();
        var previous = migrations[migrations.IndexOf(RequiredMigration) - 1];
        await db.GetService<IMigrator>().MigrateAsync(previous, ct);
        await FillAsync(db, logger, ct);
    }

    // Table and column names come from the fixed list above, never from input.
#pragma warning disable EF1002
    public static async Task FillAsync(AeroFlightDbContext db, ILogger logger, CancellationToken ct)
    {
        var resolver = new FlightCountryTypeResolver(db);
        var failures = new List<string>();
        var filled = 0;

        foreach (var route in _routes)
        {
            var rows = await db.Database.SqlQueryRaw<Row>(
                $"""SELECT "Id", "{route.First}" AS "First", "{route.Second}" AS "Second" FROM ops."{route.Table}" WHERE "CountryType" IS NULL OR "CountryType" = ''""")
                .ToListAsync(ct);

            foreach (var group in rows.GroupBy(r => (r.First, r.Second)))
            {
                string countryType;
                try
                {
                    countryType = await resolver.ResolveAsync([group.Key.First, group.Key.Second], ct);
                }
                catch (Exception ex) when (ex is KeyNotFoundException or InvalidOperationException or ArgumentException)
                {
                    failures.Add($"{route.Table} {group.Key.First}/{group.Key.Second} ({group.Count()} rows, e.g. id {group.First().Id}): {ex.Message}");
                    continue;
                }

                var ids = group.Select(r => r.Id).ToArray();
                filled += await db.Database.ExecuteSqlRawAsync(
                    $$"""UPDATE ops."{{route.Table}}" SET "CountryType" = {0} WHERE "Id" = ANY({1})""", [countryType, ids], ct);
            }
        }

        if (failures.Count > 0)
            throw new InvalidOperationException(
                "Country type cannot be required yet: these routes have no computable country type. Each route airport must exist and at least one of them "
                + "must belong to a country with a country type; fix that reference data, then run the migrator again. " + string.Join(" | ", failures));

        logger.LogInformation("Filled the country type of {Count} flight rows.", filled);
    }

#pragma warning restore EF1002

    private sealed record Row(long Id, string? First, string? Second);
}
