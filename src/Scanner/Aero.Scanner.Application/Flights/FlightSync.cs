using Aero.Scanner.Application.Interfaces;
using Aero.Scanner.Application.TextMessages;
using Aero.Scanner.Domain.Aggregates.Flights;
using Aero.Scanner.Domain.Aggregates.HandlingContracts;
using Aero.Scanner.Domain.Aggregates.Mappings;
using Aero.Scanner.Domain.Enums;
using Aero.Shared.Contracts.Messaging;
using Aero.Shared.Messaging;
using Microsoft.EntityFrameworkCore;

namespace Aero.Scanner.Application.Flights;

// A flight as the flight system (an AODB such as Aero Flight) reports it, from its API or from an update message.
// Direction is FlightStatusMap.Arrival or Departure. OtherAirport is the origin of an arrival or the final destination of a departure.
// StopAirport is the last stop before an arrival gets here or the next stop of a departure; empty means a direct flight.
// StatusCode is the AODB's status code, translated through the Flight Status Maps. Belts are the baggage belt codes
// separated by commas: empty clears them, null leaves them as they are. CountryType is the type of the route (international,
// domestic...) as the flight system worked it out from the routing; null leaves it as it is.
public sealed record SyncedFlight(
    string Direction, string RemoteId, string AirlineCode, string FlightNumber,
    DateTime ScheduledUtc, DateTime? EstimatedUtc, string? OtherAirport, string? StatusCode,
    string? Terminal, string? Registration, string? ParkPosition, string? Belts, string? CountryType = null,
    string? StopAirport = null);

public interface IFlightSyncService
{
    /// <summary>Adds the flights that are new and updates the ones the Scanner already has (matched on the flight system's id).</summary>
    Task ApplyAsync(IReadOnlyList<SyncedFlight> flights, CancellationToken ct);

    /// <summary>
    /// The flight was deleted in the flight system. It is deleted here too when it has no passenger, bag or reconciliation data;
    /// otherwise it stays and is marked cancelled. False when the Scanner does not have it.
    /// </summary>
    Task<bool> RemoveAsync(string direction, string remoteId, CancellationToken ct);
}

public sealed class FlightSyncService(IScannerDbContext db, ITenantTimeZone timeZone, IInboxStore inbox) : IFlightSyncService
{
    public async Task ApplyAsync(IReadOnlyList<SyncedFlight> flights, CancellationToken ct)
    {
        if (flights.Count == 0)
            return;

        var maps = (await db.FlightStatusMapSet.AsNoTracking().ToListAsync(ct))
            .ToDictionary(m => (m.Direction, m.SourceStatus), m => m.TargetStatus);

        var contracts = await LoadContractsAsync(flights, ct);
        // What messages that came before their flight are waiting for.
        var wake = new HashSet<string>(StringComparer.Ordinal);

        foreach (var group in flights.GroupBy(f => f.Direction))
        {
            var rows = group.GroupBy(f => f.RemoteId).Select(g => g.Last()).ToList();
            if (group.Key == FlightStatusMap.Arrival)
                await ApplyArrivalsAsync(rows, maps, contracts, wake, ct);
            else
                await ApplyDeparturesAsync(rows, maps, contracts, wake, ct);
        }

        await db.SaveChangesAsync(ct);
        // After the save: a woken message must find the flight.
        await inbox.WakeAsync(wake, ct);
    }

    public async Task<bool> RemoveAsync(string direction, string remoteId, CancellationToken ct)
    {
        if (direction == FlightStatusMap.Arrival)
        {
            var flight = await db.ArrivalFlightSet.FirstOrDefaultAsync(f => f.RemoteSystemId == remoteId, ct);
            if (flight is null)
                return false;

            var hasData = await db.ArrivalFlightPassengerSet.AnyAsync(p => p.FlightId == flight.Id, ct)
                || await db.ArrivalFlightReconciliationSet.AnyAsync(r => r.FlightId == flight.Id, ct);
            if (hasData)
                flight.SetFlightStatus(ArrivalFlightStatus.Cancelled);
            else
                db.ArrivalFlightSet.Remove(flight);
        }
        else
        {
            var flight = await db.DepartureFlightSet.FirstOrDefaultAsync(f => f.RemoteSystemId == remoteId, ct);
            if (flight is null)
                return false;

            var hasData = await db.DepartureFlightPassengerSet.AnyAsync(p => p.FlightId == flight.Id, ct)
                || await db.DepartureFlightReconciliationSet.AnyAsync(r => r.FlightId == flight.Id, ct);
            if (hasData)
                flight.SetFlightStatus(DepartureFlightStatus.Cancelled);
            else
                db.DepartureFlightSet.Remove(flight);
        }

        await db.SaveChangesAsync(ct);
        return true;
    }

    // The active handling contracts that cover the dates of the flights, loaded once for the batch.
    private async Task<List<AirlineHandlingContract>> LoadContractsAsync(IReadOnlyList<SyncedFlight> flights, CancellationToken ct)
    {
        var from = flights.Min(f => f.ScheduledUtc);
        var to = flights.Max(f => f.ScheduledUtc);
        return await db.HandlingContractSet.AsNoTracking()
            .Include(c => c.FlightNumbers)
            .Where(c => c.IsActive && c.ValidFrom <= to && c.ValidTo >= from)
            .ToListAsync(ct);
    }

    // The handling company of the contract that covers the flight, null when there is none. A contract for specific flight
    // numbers wins over one for the whole airline; the newest contract wins among equals.
    private static string? HandlerOf(List<AirlineHandlingContract> contracts, string airlineCode, string flightNumber, DateTime scheduled)
    {
        var covering = contracts
            .Where(c => string.Equals(c.AirlineCode, airlineCode, StringComparison.OrdinalIgnoreCase) && c.ValidFrom <= scheduled && c.ValidTo >= scheduled)
            .ToList();
        var contract = covering
            .Where(c => c.IsSpecific && c.FlightNumbers.Any(n => FlightNumbers.Canonical(c.AirlineCode, n.FlightNumber) == flightNumber))
            .MaxBy(c => c.CreatedAt)
            ?? covering.Where(c => !c.IsSpecific).MaxBy(c => c.CreatedAt);
        return contract?.HandlingCompanyCode;
    }

    private async Task ApplyArrivalsAsync(List<SyncedFlight> rows, Dictionary<(string, string), string> maps, List<AirlineHandlingContract> contracts,
        HashSet<string> wake, CancellationToken ct)
    {
        var ids = rows.Select(r => r.RemoteId).ToList();
        var existing = await db.ArrivalFlightSet.Where(f => ids.Contains(f.RemoteSystemId)).ToDictionaryAsync(f => f.RemoteSystemId, ct);

        foreach (var row in rows)
        {
            var airport = Airport(row.OtherAirport);
            var stop = string.IsNullOrWhiteSpace(row.StopAirport) ? airport : Airport(row.StopAirport);
            var status = Translate(maps, row, out ArrivalFlightStatus mapped) ? mapped : (ArrivalFlightStatus?)null;
            var localDate = timeZone.LocalDate(row.ScheduledUtc);
            if (!existing.TryGetValue(row.RemoteId, out var flight))
            {
                flight = ArrivalFlight.Create(row.RemoteId, Trim(row.AirlineCode, 6), row.FlightNumber, stop, airport, row.ScheduledUtc, localDate, row.EstimatedUtc);
                db.ArrivalFlightSet.Add(flight);
            }
            else
            {
                flight.SetFlightData(Trim(row.AirlineCode, 6), row.FlightNumber);
                flight.SetOperationsDateTime(row.ScheduledUtc, localDate, row.EstimatedUtc);
                flight.SetRoute(stop, airport);
            }

            wake.Add(InboxKeys.FlightWait(MessageStreams.Arrival, flight.AirlineCode, flight.FlightNumber));
            if (status is { } s)
                flight.SetFlightStatus(s);
            if (!string.IsNullOrWhiteSpace(row.Terminal)) flight.SetTerminal(Trim(row.Terminal, 10));
            if (!string.IsNullOrWhiteSpace(row.Registration)) flight.SetRegistration(row.Registration);
            if (!string.IsNullOrWhiteSpace(row.ParkPosition)) flight.SetParkingPosition(row.ParkPosition);
            if (row.Belts is not null) flight.SetCarousel(Belts(row.Belts));
            if (!string.IsNullOrWhiteSpace(row.CountryType)) flight.SetCountryType(Trim(row.CountryType.Trim(), 10));
            // A flight without a contract keeps no handler (or the one assigned by hand); the lists show it differently.
            if (HandlerOf(contracts, flight.AirlineCode, flight.FlightNumber, row.ScheduledUtc) is { } handler)
                flight.SetHandlingCompany(handler);
        }
    }

    private async Task ApplyDeparturesAsync(List<SyncedFlight> rows, Dictionary<(string, string), string> maps, List<AirlineHandlingContract> contracts,
        HashSet<string> wake, CancellationToken ct)
    {
        var ids = rows.Select(r => r.RemoteId).ToList();
        var existing = await db.DepartureFlightSet.Where(f => ids.Contains(f.RemoteSystemId)).ToDictionaryAsync(f => f.RemoteSystemId, ct);

        foreach (var row in rows)
        {
            var airport = Airport(row.OtherAirport);
            var stop = string.IsNullOrWhiteSpace(row.StopAirport) ? airport : Airport(row.StopAirport);
            var status = Translate(maps, row, out DepartureFlightStatus mapped) ? mapped : (DepartureFlightStatus?)null;
            var localDate = timeZone.LocalDate(row.ScheduledUtc);
            if (!existing.TryGetValue(row.RemoteId, out var flight))
            {
                flight = DepartureFlight.Create(row.RemoteId, Trim(row.AirlineCode, 6), row.FlightNumber, stop, airport, row.ScheduledUtc, localDate, row.EstimatedUtc);
                db.DepartureFlightSet.Add(flight);
            }
            else
            {
                flight.SetFlightData(Trim(row.AirlineCode, 6), row.FlightNumber);
                flight.SetOperationsDateTime(row.ScheduledUtc, localDate, row.EstimatedUtc);
                flight.SetRoute(stop, airport);
            }

            wake.Add(InboxKeys.FlightWait(MessageStreams.Departure, flight.AirlineCode, flight.FlightNumber));
            if (status is { } s)
                flight.SetFlightStatus(s);
            if (!string.IsNullOrWhiteSpace(row.Terminal)) flight.SetTerminal(Trim(row.Terminal, 10));
            if (!string.IsNullOrWhiteSpace(row.Registration)) flight.SetRegistration(row.Registration);
            if (!string.IsNullOrWhiteSpace(row.ParkPosition)) flight.SetParkingPosition(row.ParkPosition);
            if (row.Belts is not null) flight.SetChute(Belts(row.Belts));
            if (!string.IsNullOrWhiteSpace(row.CountryType)) flight.SetCountryType(Trim(row.CountryType.Trim(), 10));
            // A flight without a contract keeps no handler (or the one assigned by hand); the lists show it differently.
            if (HandlerOf(contracts, flight.AirlineCode, flight.FlightNumber, row.ScheduledUtc) is { } handler)
                flight.SetHandlingCompany(handler);
        }
    }

    // A status code without a mapping leaves the flight's status as it is (a new flight starts as Scheduled).
    private static bool Translate<TStatus>(Dictionary<(string, string), string> maps, SyncedFlight row, out TStatus status)
        where TStatus : struct, Enum
    {
        status = default;
        return !string.IsNullOrWhiteSpace(row.StatusCode)
            && maps.TryGetValue((row.Direction, row.StatusCode.Trim().ToUpperInvariant()), out var target)
            && Enum.TryParse(target, out status);
    }

    private static string Airport(string? code) => Trim(code ?? string.Empty, 3);

    private static string? Belts(string? codes)
    {
        var joined = string.Join(',', (codes ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        return joined.Length == 0 ? null : Trim(joined, 30);
    }

    private static string Trim(string value, int max) => value.Length <= max ? value : value[..max];
}
