using Aero.Scanner.Contracts.Consts;
using Aero.Scanner.Application.Interfaces;
using Aero.Scanner.Domain.Aggregates.Flights;
using Aero.Scanner.Domain.Aggregates.Reconciliations;
using Aero.Scanner.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Aero.Scanner.Application.Dashboard;

/// <summary>Brings the data the dashboard shows up to date for the current tenant. Runs from a background worker, not from a request.</summary>
public interface IDashboardRefreshService
{
    Task<DashboardRefreshResult> RefreshAsync(CancellationToken ct);
}

public sealed record DashboardRefreshResult(int FlightsInWindow, int StatusesChanged, int ReconciliationsWritten);

internal sealed class DashboardRefreshService(IScannerDbContext db, TimeProvider clock) : IDashboardRefreshService
{
    // Only flights close to their departure are worked on; older or later ones are left as the flight system reported them.
    private static readonly TimeSpan _lookBack = TimeSpan.FromHours(6);
    private static readonly TimeSpan _lookAhead = TimeSpan.FromHours(12);
    private static readonly TimeSpan _finalCallBefore = TimeSpan.FromMinutes(15);

    // Statuses this service sets itself from the check-in and gate state; it may also take them back.
    private static readonly DepartureFlightStatus[] _derived =
        [DepartureFlightStatus.CheckInOpen, DepartureFlightStatus.Boarding, DepartureFlightStatus.FinalCall, DepartureFlightStatus.GateClosed];

    public async Task<DashboardRefreshResult> RefreshAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var from = now - _lookBack;
        var to = now + _lookAhead;

        var flights = await db.DepartureFlightSet
            .Where(f => f.ScheduledDateTime >= from && f.ScheduledDateTime <= to)
            .ToListAsync(ct);
        if (flights.Count == 0)
            return new DashboardRefreshResult(0, 0, 0);

        var resourceMaps = await LoadResourceMapsAsync(ct);

        var changed = 0;
        foreach (var flight in flights)
        {
            var status = DeriveStatus(flight, now, resourceMaps);
            if (status is not null && status != flight.FlightStatus)
            {
                flight.SetFlightStatus(status.Value);
                changed++;
            }
        }

        var written = await RebuildReconciliationsAsync(flights, ct);

        if (changed > 0 || written > 0)
            await db.SaveChangesAsync(ct);
        return new DashboardRefreshResult(flights.Count, changed, written);
    }

    // Source resource statuses and the code each one stands for, as an operator keeps them on the Resource Status Maps page.
    private async Task<Dictionary<(string Resource, string Status), string>> LoadResourceMapsAsync(CancellationToken ct)
    {
        var maps = await db.ResourceStatusMapSet.AsNoTracking()
            .Where(m => m.SourceResourceName == ResourceNames.Gate || m.SourceResourceName == ResourceNames.CheckIn)
            .ToListAsync(ct);

        return maps.ToDictionary(
            m => (m.SourceResourceName.ToUpperInvariant(), m.SourceResourceStatus.ToUpperInvariant()),
            m => m.TargetResourceStatus.Trim().ToUpperInvariant());
    }

    // A flight keeps the status of its gate and check-in either as the code or as the source status; the map turns the latter into the code.
    private static string? ResolveCode(string resource, string? stored, Dictionary<(string Resource, string Status), string> maps)
    {
        if (string.IsNullOrWhiteSpace(stored))
            return null;

        var key = stored.Trim().ToUpperInvariant();
        return maps.TryGetValue((resource.ToUpperInvariant(), key), out var code) ? code : key;
    }

    // The status the check-in and gate say the flight is in, or null when the flight is not ours to change.
    private static DepartureFlightStatus? DeriveStatus(
        DepartureFlight flight, DateTime now, Dictionary<(string Resource, string Status), string> maps)
    {
        if (flight.FlightStatus is DepartureFlightStatus.Departed or DepartureFlightStatus.Cancelled or DepartureFlightStatus.Completed)
            return null;

        var gate = ResolveCode(ResourceNames.Gate, flight.GateStatus, maps);
        var checkIn = ResolveCode(ResourceNames.CheckIn, flight.CheckInStatus, maps);

        if (gate == ResourceStatusCodes.Closed)
            return DepartureFlightStatus.GateClosed;

        if (gate == ResourceStatusCodes.Open)
        {
            var untilDeparture = (flight.EstimatedDateTime ?? flight.ScheduledDateTime) - now;
            return untilDeparture <= _finalCallBefore ? DepartureFlightStatus.FinalCall : DepartureFlightStatus.Boarding;
        }

        if (checkIn == ResourceStatusCodes.Open)
            return DepartureFlightStatus.CheckInOpen;

        // Check-in and gate are both closed or unknown again: fall back to the plain schedule state.
        if (_derived.Contains(flight.FlightStatus))
            return flight.EstimatedDateTime is null ? DepartureFlightStatus.Scheduled : DepartureFlightStatus.Estimated;

        return null;
    }

    // Counts come from the bag tables. A flight without bags keeps whatever record it has.
    private async Task<int> RebuildReconciliationsAsync(List<DepartureFlight> flights, CancellationToken ct)
    {
        var ids = flights.Select(f => f.Id).ToList();

        var counts = await db.DepartureBagSet
            .Where(b => !b.IsDeleted && ids.Contains(b.FlightPassenger.FlightId))
            .GroupBy(b => new { b.FlightPassenger.FlightId, b.DepartureBaggageStatus })
            .Select(g => new
            {
                g.Key.FlightId,
                Status = g.Key.DepartureBaggageStatus,
                Total = g.Count(),
                Onward = g.Count(b => b.IsOnward),
                Rush = g.Count(b => b.RushReason != null),
                NotBoarded = g.Count(b => !b.IsPassengerBoarded)
            })
            .ToListAsync(ct);
        if (counts.Count == 0)
            return 0;

        var records = await db.DepartureFlightReconciliationSet
            .Where(r => ids.Contains(r.FlightId))
            .ToDictionaryAsync(r => r.FlightId, ct);

        var written = 0;
        foreach (var flight in flights)
        {
            var rows = counts.Where(c => c.FlightId == flight.Id).ToList();
            if (rows.Count == 0)
                continue;

            int Of(params DepartureBaggageStatus[] s) => rows.Where(r => s.Contains(r.Status)).Sum(r => r.Total);

            var loaded = Of(DepartureBaggageStatus.Loaded);
            var forceLoaded = Of(DepartureBaggageStatus.ForceLoaded);
            var waiting = Of(DepartureBaggageStatus.Waiting, DepartureBaggageStatus.Sorted);
            var unknown = Of(DepartureBaggageStatus.Unknown);
            var offloaded = Of(DepartureBaggageStatus.UnLoaded);
            var toBeOffloaded = Of(DepartureBaggageStatus.ToBeOffload);
            var transferred = Of(DepartureBaggageStatus.Transferred);
            var expected = rows.Where(r => r.Status is not (DepartureBaggageStatus.Deleted or DepartureBaggageStatus.Cancelled)).Sum(r => r.Total);

            // Once the gate is closed, a bag that was never loaded is missing; before that it is only waiting.
            var closed = flight.FlightStatus is DepartureFlightStatus.GateClosed or DepartureFlightStatus.Departed or DepartureFlightStatus.Completed;
            var missing = unknown + (closed ? waiting : 0);

            if (!records.TryGetValue(flight.Id, out var record))
            {
                record = DepartureFlightReconciliation.Create(flight.Id);
                db.DepartureFlightReconciliationSet.Add(record);
                records[flight.Id] = record;
            }

            // transferMissing and priority have no source in the bag tables yet, so the values already on the record stay.
            record.UpdateStats(
                expected: expected,
                loaded: loaded,
                offloaded: offloaded,
                toBeOffloaded: toBeOffloaded,
                waiting: waiting,
                missing: missing,
                reconciled: loaded + forceLoaded,
                forceLoaded: forceLoaded,
                onward: rows.Sum(r => r.Onward),
                transferLoaded: transferred,
                transferMissing: record.TransferMissingBagCount,
                notBoardedPassenger: closed ? rows.Sum(r => r.NotBoarded) : 0,
                rush: rows.Sum(r => r.Rush),
                priority: record.PriorityBagCount);

            if (flight.FlightStatus is DepartureFlightStatus.Departed or DepartureFlightStatus.Completed)
                record.MarkFinal();
            written++;
        }
        return written;
    }
}
