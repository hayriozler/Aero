using Aero.Flight.Domain.Metadatas;
using Aero.Flight.Domain.Ops;
using Aero.Flight.Domain.Ops.Delays;
using Aero.Flight.Domain.Ops.MovementMessages;
using Aero.Flight.Domain.Ops.Passengers;
using Aero.Flight.Domain.Ops.Resources;
using Aero.Flight.Domain.Ops.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Aero.Flight.Infrastructure.Persistence;

// Refuses a save that changes a flight stored as invoiced (INV), or anything belonging to one. Every writer saves through
// the context, so this covers the API, inbound messages and jobs. ExecuteUpdate, ExecuteDelete and SQL bypass it.
public static class BilledFlightGuard
{
    private static readonly (string? Arrival, string? Departure) _arrival = ("FlightId", null);
    private static readonly (string? Arrival, string? Departure) _departure = (null, "FlightId");
    private static readonly (string? Arrival, string? Departure) _both = ("ArrivalFlightId", "DepartureFlightId");

    // The properties of each flight child that name its flight. A test checks that no child is missing.
    public static IReadOnlyDictionary<Type, (string? Arrival, string? Departure)> Children { get; } =
        new Dictionary<Type, (string?, string?)>
        {
            [typeof(OpsArrivalGate)] = _arrival,
            [typeof(OpsArrivalBelt)] = _arrival,
            [typeof(OpsArrivalCodeShare)] = _arrival,
            [typeof(OpsArrivalDelay)] = _arrival,
            [typeof(OpsArrivalMovementMessage)] = _arrival,
            [typeof(OpsArrivalPassenger)] = _arrival,
            [typeof(OpsArrivalService)] = _arrival,
            [typeof(OpsDepartureGate)] = _departure,
            [typeof(OpsDepartureBelt)] = _departure,
            [typeof(OpsCounter)] = _departure,
            [typeof(OpsDepartureCodeShare)] = _departure,
            [typeof(OpsDepartureDelay)] = _departure,
            [typeof(OpsDepartureMovementMessage)] = _departure,
            [typeof(OpsDeparturePassenger)] = _departure,
            [typeof(OpsDepartureService)] = _departure,
            [typeof(OpsFlightParkPosition)] = _both,
            [typeof(OpsTransferPassenger)] = _both,
        };

    public static async Task EnsureAsync(DbContext context, CancellationToken ct)
    {
        var (arrivals, departures) = Touched(context);
        if (arrivals.Count > 0 && await BilledArrivals(context, arrivals).FirstOrDefaultAsync(ct) is { } arrival)
            throw new BilledFlightException($"Arrival {arrival}");
        if (departures.Count > 0 && await BilledDepartures(context, departures).FirstOrDefaultAsync(ct) is { } departure)
            throw new BilledFlightException($"Departure {departure}");
    }

    public static void Ensure(DbContext context)
    {
        var (arrivals, departures) = Touched(context);
        if (arrivals.Count > 0 && BilledArrivals(context, arrivals).FirstOrDefault() is { } arrival)
            throw new BilledFlightException($"Arrival {arrival}");
        if (departures.Count > 0 && BilledDepartures(context, departures).FirstOrDefault() is { } departure)
            throw new BilledFlightException($"Departure {departure}");
    }

    // Read from the database, so the save that bills a flight is still allowed.
    private static IQueryable<string> BilledArrivals(DbContext context, HashSet<long> ids) => context.Set<ArrivalFlight>()
        .AsNoTracking()
        .Where(f => ids.Contains(f.Id) && f.Status == FlightStatusCodes.Invoiced)
        .Select(f => f.AirlineCode + f.FlightNumber);

    private static IQueryable<string> BilledDepartures(DbContext context, HashSet<long> ids) => context.Set<DepartureFlight>()
        .AsNoTracking()
        .Where(f => ids.Contains(f.Id) && f.Status == FlightStatusCodes.Invoiced)
        .Select(f => f.AirlineCode + f.FlightNumber);

    private static (HashSet<long> Arrivals, HashSet<long> Departures) Touched(DbContext context)
    {
        var arrivals = new HashSet<long>();
        var departures = new HashSet<long>();

        foreach (var entry in context.ChangeTracker.Entries())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted))
                continue;

            if (entry.Entity is ArrivalFlight arrival)
            {
                if (entry.State != EntityState.Added)
                    arrivals.Add(arrival.Id);
            }
            else if (entry.Entity is DepartureFlight departure)
            {
                if (entry.State != EntityState.Added)
                    departures.Add(departure.Id);
            }
            else if (entry.Entity is FlightLoadInfo && entry.Metadata.FindOwnership() is { } ownership)
            {
                Collect(ownership.PrincipalEntityType.ClrType == typeof(ArrivalFlight) ? arrivals : departures, entry, "FlightId");
            }
            else if (Children.TryGetValue(entry.Metadata.ClrType, out var properties))
            {
                if (properties.Arrival is { } arrivalProperty)
                    Collect(arrivals, entry, arrivalProperty);
                if (properties.Departure is { } departureProperty)
                    Collect(departures, entry, departureProperty);
            }
        }

        return (arrivals, departures);
    }

    // The old value too, so a row cannot be moved off an invoiced flight.
    private static void Collect(HashSet<long> ids, EntityEntry entry, string propertyName)
    {
        var property = entry.Property(propertyName);
        if (property.CurrentValue is long current)
            ids.Add(current);
        if (entry.State != EntityState.Added && property.OriginalValue is long original)
            ids.Add(original);
    }
}
