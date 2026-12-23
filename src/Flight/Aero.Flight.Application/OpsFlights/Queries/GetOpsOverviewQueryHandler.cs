using Aero.Flight.Application.Interfaces;
using Aero.Flight.Domain.Metadatas;
using Aero.Flight.Domain.Ops;
using Aero.Flight.Domain.Ops.Resources;
using Aero.Shared.Application;
using Microsoft.EntityFrameworkCore;

namespace Aero.Flight.Application.OpsFlights.Queries;

public sealed class GetOpsOverviewQueryHandler(IFlightDbContext db) : IQueryHandler<GetOpsOverviewQuery, OpsOverview>
{
    private static readonly string[] _departedStatuses =
        [FlightStatusCodes.OffBlock, FlightStatusCodes.Airborne, FlightStatusCodes.Cancelled];

    public async Task<OpsOverview> HandleAsync(GetOpsOverviewQuery query, CancellationToken ct)
    {
        var date = query.Date;

        var arrivals = await db.Query<ArrivalFlight>()
            .Where(a => a.FlightDate == date)
            .Select(a => new ArrivalRaw(
                a.Id, a.FlightNumber, a.Sta, a.Eta, a.OnBlock, a.Status,
                a.OriginAirportCode, a.PreviousAirportCode,
                a.OpsGates.Where(g => g.Code != null).Select(g => g.Code!).ToList(),
                a.OpsBelts.Where(b => b.Code != null).Select(b => b.Code!).ToList()))
            .ToListAsync(ct);

        var departures = await db.Query<DepartureFlight>()
            .Where(d => d.FlightDate == date)
            .Select(d => new DepartureRaw(
                d.Id, d.FlightNumber, d.Std, d.Etd, d.Status,
                d.DestinationAirportCode, d.NextAirportCode,
                d.OpsGates.Where(g => g.Code != null).Select(g => g.Code!).ToList(),
                d.OpsBelts.Where(b => b.Code != null).Select(b => b.Code!).ToList(),
                d.OpsCounters.Where(c => c.Code != null).Select(c => c.Code!).ToList()))
            .ToListAsync(ct);

        var parkPositionCodes = await db.Query<OpsFlightParkPosition>()
            .Where(p => p.Code != null && (
                (p.ArrivalFlight != null && p.ArrivalFlight.FlightDate == date) ||
                (p.DepartureFlight != null && p.DepartureFlight.FlightDate == date)))
            .Select(p => p.Code!)
            .Distinct()
            .ToListAsync(ct);

        var movementTimes = arrivals.Select(a => new OpsMovementTime(a.Sta, "Arrival"))
            .Concat(departures.Select(d => new OpsMovementTime(d.Std, "Departure")))
            .ToList();

        var resourceOccupancy = new List<OpsResourceOccupancy>
        {
            new("Gate", arrivals.SelectMany(a => a.Gates).Concat(departures.SelectMany(d => d.Gates)).Distinct().Count()),
            new("Counter", departures.SelectMany(d => d.Counters).Distinct().Count()),
            new("ArrivalBelt", arrivals.SelectMany(a => a.Belts).Distinct().Count()),
            new("DepartureBelt", departures.SelectMany(d => d.Belts).Distinct().Count()),
            new("ParkPosition", parkPositionCodes.Count),
        };

        var unallocatedGates = arrivals.Count(a => a.Gates.Count == 0) + departures.Count(d => d.Gates.Count == 0);

        var nextOffBlocks = departures
            .Where(d => !_departedStatuses.Contains(d.Status))
            .OrderBy(d => d.Etd ?? d.Std)
            .Take(6)
            .Select(d => new OpsUpcomingDeparture(
                d.Id, FlightCodeFormatter.Format(null, d.FlightNumber), d.DestinationAirportCode, d.NextAirportCode,
                d.Std, d.Etd, d.Gates.FirstOrDefault(), d.Status))
            .ToList();

        var nextOnBlocks = arrivals
            .Where(a => a.OnBlock is null && a.Status != FlightStatusCodes.Cancelled)
            .OrderBy(a => a.Eta ?? a.Sta)
            .Take(6)
            .Select(a => new OpsUpcomingArrival(
                a.Id, FlightCodeFormatter.Format(a.FlightNumber, null), a.OriginAirportCode, a.PreviousAirportCode,
                a.Sta, a.Eta, a.Gates.FirstOrDefault(), a.Status))
            .ToList();

        return new OpsOverview(arrivals.Count, departures.Count, unallocatedGates, movementTimes, resourceOccupancy, nextOffBlocks, nextOnBlocks);
    }

    private sealed record ArrivalRaw(
        long Id, string FlightNumber, DateTimeOffset Sta, DateTimeOffset? Eta, DateTimeOffset? OnBlock, string Status,
        string OriginAirportCode, string PreviousAirportCode, List<string> Gates, List<string> Belts);

    private sealed record DepartureRaw(
        long Id, string FlightNumber, DateTimeOffset Std, DateTimeOffset? Etd, string Status,
        string DestinationAirportCode, string NextAirportCode, List<string> Gates, List<string> Belts, List<string> Counters);
}
