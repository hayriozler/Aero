using Aero.Flight.Application.Interfaces;
using Aero.Flight.Domain.Ops;
using Aero.Shared.Domain;
using Microsoft.EntityFrameworkCore;

namespace Aero.Flight.Application.OpsFlights;

/// <summary>
/// The flight date is the day of the scheduled time (STA/STD) at the station: the configuration Display.TimeZone (the
/// tenant's FLIGHT.TimeZone), else UTC. A cancelled flight still counts for its day, a deleted one is gone
/// A flight number is used once per direction and flight date, whatever the airline code; case and spaces do not count.
/// The database has the same rule as a unique index (migration UniqueFlightPerDay). Estimated and actual times play no part.
/// </summary>
public sealed class FlightDay(TimeZoneInfo zone)
{
    public const string TimeZoneConfigName = "Display.TimeZone";

    public static async Task<FlightDay> LoadAsync(IFlightDbContext db, CancellationToken ct)
    {
        var id = await db.Query<AeroConfiguration>()
            .Where(c => c.ConfigurationName == TimeZoneConfigName)
            .Select(c => c.Value)
            .FirstOrDefaultAsync(ct);
        return new FlightDay(id is not null && TimeZoneInfo.TryFindSystemTimeZoneById(id, out var found) ? found : TimeZoneInfo.Utc);
    }

    public DateOnly Of(DateTimeOffset scheduled) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(scheduled, zone).DateTime);

    // "TK 100" and "tk100" are the same number.
    public static string NumberKey(string flightNumber) => flightNumber.Replace(" ", "", StringComparison.Ordinal).ToUpperInvariant();

    public static Task<bool> IsTakenAsync<TFlight>(IFlightDbContext db, string flightNumber, DateOnly flightDate,
        long exceptId, CancellationToken ct) where TFlight : OpsFlight
    {
        var key = NumberKey(flightNumber);
#pragma warning disable CA1304, CA1311, CA1862 // Translated to SQL upper() and replace().
        return db.Query<TFlight>().AnyAsync(f => f.Id != exceptId && f.FlightDate == flightDate
            && f.FlightNumber.Replace(" ", "").ToUpper() == key, ct);
#pragma warning restore CA1304, CA1311, CA1862
    }

    /// <summary>
    /// Saves; false when another request took the flight number first and the unique index refused this one. Inside a
    /// transaction (the inbox) the error is passed on: the inbox records it for the message.
    /// </summary>
    public static async Task<bool> TrySaveAsync(IFlightDbContext db, Func<Task<bool>> isTaken, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException) when (db.Database.CurrentTransaction is null)
        {
            if (!await isTaken())
                throw;
            // Left tracked, the refused changes would be sent again with the next save.
            foreach (var entry in db.ChangeTracker.Entries().Where(e => e.State != EntityState.Unchanged).ToList())
                entry.State = EntityState.Detached;
            return false;
        }
    }
}
