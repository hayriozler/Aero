using Aero.Fids.Domain.Flights;
using Aero.Fids.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Aero.Fids.Migrations.Seeders;

internal sealed partial class StatusMappingSeeder(FidsDbContext db, ILogger<StatusMappingSeeder> logger)
{
    private static readonly (string Dimension, string? FlightType, string ExternalValue, string InternalValue)[] _defaults =
    [
        // flight_status.csv — direction-agnostic codes.
        (StatusMappingDimensions.Flight, null, "SKD", InternalFlightStatuses.Scheduled),
        (StatusMappingDimensions.Flight, null, "EST", InternalFlightStatuses.Scheduled),
        (StatusMappingDimensions.Flight, null, "OFB", InternalFlightStatuses.Departed),
        (StatusMappingDimensions.Flight, null, "AIR", InternalFlightStatuses.Departed),
        (StatusMappingDimensions.Flight, null, "LND", InternalFlightStatuses.Landed),
        (StatusMappingDimensions.Flight, null, "ONB", InternalFlightStatuses.Landed),
        (StatusMappingDimensions.Flight, null, "CNL", InternalFlightStatuses.Cancelled),
        (StatusMappingDimensions.Flight, null, "DIV", InternalFlightStatuses.Diverted),

        // flight_status.csv — "the whole process is over" codes mean a different internal status
        // depending on direction (departed vs. landed).
        (StatusMappingDimensions.Flight, "Departure", "COM", InternalFlightStatuses.Departed),
        (StatusMappingDimensions.Flight, "Departure", "INV", InternalFlightStatuses.Completed),
        (StatusMappingDimensions.Flight, "Arrival", "COM", InternalFlightStatuses.Landed),
        (StatusMappingDimensions.Flight, "Arrival", "INV", InternalFlightStatuses.Completed),

        // gate_statuses.csv — codes flagged is_open/is_close, plus Available/Assigned/Out of Service, which are
        // "not open" rather than an unknown state. Boarding and FinalCall are left for the tenant to decide.
        (StatusMappingDimensions.Gate, null, "O", InternalResourceStatuses.Open),
        (StatusMappingDimensions.Gate, null, "C", InternalResourceStatuses.Closed),
        (StatusMappingDimensions.Gate, null, "A", InternalResourceStatuses.Closed),
        (StatusMappingDimensions.Gate, null, "S", InternalResourceStatuses.Closed),
        (StatusMappingDimensions.Gate, null, "X", InternalResourceStatuses.Closed),

        // counter_statuses.csv — a counter assigned to a flight but not yet opened is closed to the public.
        (StatusMappingDimensions.Counter, null, "O", InternalResourceStatuses.Open),
        (StatusMappingDimensions.Counter, null, "C", InternalResourceStatuses.Closed),
        (StatusMappingDimensions.Counter, null, "A", InternalResourceStatuses.Closed),
        (StatusMappingDimensions.Counter, null, "S", InternalResourceStatuses.Closed),
        (StatusMappingDimensions.Counter, null, "X", InternalResourceStatuses.Closed),

        // arrivalbelt_statuses.csv — Assigned is the open value; Last Bag (L) is left for the tenant to decide.
        (StatusMappingDimensions.Belt, "Arrival", "S", InternalResourceStatuses.Open),
        (StatusMappingDimensions.Belt, "Arrival", "F", InternalResourceStatuses.Open), // First Bag on Belt: the belt is delivering
        (StatusMappingDimensions.Belt, "Arrival", "C", InternalResourceStatuses.Closed),
        (StatusMappingDimensions.Belt, "Arrival", "A", InternalResourceStatuses.Closed),
        (StatusMappingDimensions.Belt, "Arrival", "X", InternalResourceStatuses.Closed),

        // departurebelt_statuses.csv — Assigned is the open value; Occupied (O) is left for the tenant to decide.
        (StatusMappingDimensions.Belt, "Departure", "S", InternalResourceStatuses.Open),
        (StatusMappingDimensions.Belt, "Departure", "C", InternalResourceStatuses.Closed),
        (StatusMappingDimensions.Belt, "Departure", "A", InternalResourceStatuses.Closed),
        (StatusMappingDimensions.Belt, "Departure", "X", InternalResourceStatuses.Closed),
    ];

    private static readonly Dictionary<string, string> _renamedFlightStatuses = new()
    {
        ["BIL"] = "INV",
        ["OCC"] = "COM",
        ["OFF"] = "AIR",
        ["TMO"] = "EST",
        ["TD"] = "LND",
        ["XLD"] = "CNL",
    };

    public async Task SeedAsync(CancellationToken ct)
    {
        // Per-row rather than "table empty" — mirrors FieldMappingSeeder — so a default added later
        // still reaches tenants already seeded by an earlier version of this list, without touching
        // any row a tenant has since customized via the admin API.
        // Belt mappings used to be one set for both belt kinds. Split such a row into an arrival and a departure row,
        // keeping what the tenant set, since the two kinds have different statuses.
        var bothBelts = await db.StatusMappingSet
            .Where(m => m.Dimension == StatusMappingDimensions.Belt && m.FlightType == null)
            .ToListAsync(ct);
        foreach (var old in bothBelts)
        {
            db.StatusMappingSet.Add(StatusMapping.Create(old.Dimension, "Arrival", old.ExternalValue, old.InternalValue));
            db.StatusMappingSet.Add(StatusMapping.Create(old.Dimension, "Departure", old.ExternalValue, old.InternalValue));
            db.StatusMappingSet.Remove(old);
        }

        if (bothBelts.Count > 0)
            await db.SaveChangesAsync(ct);

        // The flight status codes were renamed (flight_status.csv). A mapping on an old code moves to the new code with the
        // meaning the tenant gave it; when the new code already has a mapping, that one stays and the old one goes (OCC
        // was a copy of COM).
        var flightRows = await db.StatusMappingSet.Where(m => m.Dimension == StatusMappingDimensions.Flight).ToListAsync(ct);
        var renamed = false;
        var taken = flightRows.Select(m => (m.FlightType, m.ExternalValue.ToUpperInvariant())).ToHashSet();
        foreach (var old in flightRows)
        {
            if (!_renamedFlightStatuses.TryGetValue(old.ExternalValue.Trim().ToUpperInvariant(), out var newCode))
                continue;

            db.StatusMappingSet.Remove(old);
            if (taken.Add((old.FlightType, newCode)))
                db.StatusMappingSet.Add(StatusMapping.Create(old.Dimension, old.FlightType, newCode, old.InternalValue));
            renamed = true;
        }

        if (renamed)
            await db.SaveChangesAsync(ct);

        // INV (invoiced: the whole process is over) used to be seeded as Departed/Landed; it now has its own status.
        var billing = await db.StatusMappingSet
            .Where(m => m.Dimension == StatusMappingDimensions.Flight && m.ExternalValue == "INV"
                && (m.InternalValue == InternalFlightStatuses.Departed || m.InternalValue == InternalFlightStatuses.Landed))
            .ToListAsync(ct);
        foreach (var mapping in billing)
            mapping.Update(InternalFlightStatuses.Completed);

        if (billing.Count > 0)
            await db.SaveChangesAsync(ct);

        var existing = await db.StatusMappingSet
            .Select(m => new { m.Dimension, m.FlightType, m.ExternalValue })
            .ToListAsync(ct);
        var existingKeys = existing.Select(m => (m.Dimension, m.FlightType, m.ExternalValue)).ToHashSet();

        var added = 0;
        foreach (var (dimension, flightType, externalValue, internalValue) in _defaults)
        {
            if (existingKeys.Contains((dimension, flightType, externalValue)))
                continue;

            db.StatusMappingSet.Add(StatusMapping.Create(dimension, flightType, externalValue, internalValue));
            added++;
        }

        if (added == 0)
            return;

        await db.SaveChangesAsync(ct);
        LogSeeded(logger, added);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Seeded {Count} default FIDS status mappings.")]
    private static partial void LogSeeded(ILogger logger, int count);
}
