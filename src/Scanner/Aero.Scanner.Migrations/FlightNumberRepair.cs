using System.Text.RegularExpressions;
using Aero.Scanner.Domain.Aggregates.Flights;
using Aero.Scanner.Domain.Interfaces;
using Aero.Scanner.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Aero.Scanner.Migrations;

/// <summary>
/// Puts the flight numbers already stored in the form of <see cref="FlightNumbers.Canonical"/>. Earlier versions cut a number to five
/// characters with its airline code in front ("TK 100" became "TK 10"), so a value with a code and that many characters may have lost
/// digits and cannot be repaired from the row: it is left as it is until the flight system sends the flight again.
/// Runs after the migrations on every start.
/// </summary>
public sealed class FlightNumberRepair(AeroScanDataContext db)
{
    private const int _batchSize = 500;
    // The numbers already in the canonical form, left out in the database so that a start does not read every flight.
    private const string _corrected = "^([1-9][0-9]{2,}|0[0-9]{2})[A-Z]?$";

    public async Task<(int Repaired, int Unrepairable)> RunAsync(CancellationToken ct)
    {
        var departures = await RepairAsync(db.DepartureFlightSet, ct);
        var arrivals = await RepairAsync(db.ArrivalFlightSet, ct);
        return (departures.Repaired + arrivals.Repaired, departures.Unrepairable + arrivals.Unrepairable);
    }

    private async Task<(int Repaired, int Unrepairable)> RepairAsync<T>(IQueryable<T> flights, CancellationToken ct) where T : class, IFlight
    {
        var repaired = 0;
        var unrepairable = 0;
        var after = 0;
        while (await flights.Where(f => EF.Property<int>(f, "Id") > after && !Regex.IsMatch(f.FlightNumber, _corrected)).OrderBy(f => EF.Property<int>(f, "Id"))
            .Take(_batchSize).ToListAsync(ct) is { Count: > 0 } batch)
        {
            after = (int)db.Entry(batch[^1]).Property("Id").CurrentValue!;
            foreach (var flight in batch)
            {
                var stored = flight.FlightNumber;
                if (FlightNumbers.Canonical(flight.AirlineCode, stored) == stored)
                    continue;
                if (!FlightNumbers.IsBareNumber(stored) && stored.Length >= FlightNumbers.MaxLength)
                    unrepairable++;
                else
                {
                    flight.SetFlightData(flight.AirlineCode, stored);
                    repaired++;
                }
            }
            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
        }
        return (repaired, unrepairable);
    }
}
