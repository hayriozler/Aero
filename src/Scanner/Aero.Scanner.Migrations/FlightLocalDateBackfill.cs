using Aero.Scanner.Application.Flights;
using Aero.Scanner.Domain.Interfaces;
using Aero.Scanner.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Aero.Scanner.Migrations;

/// <summary>
/// Gives the flights that have no local date one, from their scheduled time and the station's time zone, and rewrites their ddMMM date,
/// which used to be the UTC date. Runs after the migrations on every start; a flight that has a local date is left as it is.
/// </summary>
public sealed class FlightLocalDateBackfill(AeroScanDataContext db, ITenantTimeZone timeZone)
{
    private const int _batchSize = 500;

    /// <summary>Returns the number of flights filled.</summary>
    public async Task<int> RunAsync(CancellationToken ct) =>
        await FillAsync(db.DepartureFlightSet.Where(f => f.FlightLocalDate == null).OrderBy(f => f.Id), ct)
        + await FillAsync(db.ArrivalFlightSet.Where(f => f.FlightLocalDate == null).OrderBy(f => f.Id), ct);

    private async Task<int> FillAsync<T>(IQueryable<T> missing, CancellationToken ct) where T : class, IFlight
    {
        var filled = 0;
        while (await missing.Take(_batchSize).ToListAsync(ct) is { Count: > 0 } batch)
        {
            foreach (var flight in batch)
                flight.SetFlightLocalDate(timeZone.LocalDate(flight.ScheduledDateTime));
            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
            filled += batch.Count;
        }
        return filled;
    }
}
