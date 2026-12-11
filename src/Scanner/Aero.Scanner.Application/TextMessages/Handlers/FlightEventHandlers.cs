using Microsoft.Extensions.Logging;
using Aero.Scanner.Domain.Aggregates.Flights;
using Aero.TextMessageParser.Contracts.Responses;
using Microsoft.EntityFrameworkCore;

namespace Aero.Scanner.Application.TextMessages.Handlers;

/// <summary>
/// BCM FOM (flight open) and FCM (flight close) for a departure flight: sets <see cref="DepartureFlight.BaggageState"/> on the BRS
/// flight that matches the airline, number and date (ddMMM, as in <see cref="DepartureFlight.FlightIataDate"/>). When several BRS flights
/// share number and date (multi-sector) the one that flies to a destination of the event is used. A message older than the one that set
/// the state never changes it, so FOM cannot reopen a flight a later FCM closed, and the same event twice changes nothing.
/// </summary>
public abstract class FlightStateHandler(BrsOperations ops, string messageType, string state) : IParserEventHandler<FlightEventResponse>
{
    public string MessageType { get; } = messageType;

    public async Task<ApplyOutcome> HandleAsync(FlightEventResponse e, CancellationToken ct)
    {
        if (e.AirlineCode.Length == 0 || e.FlightNumber.Length == 0 || e.FlightDate.Length == 0)
            return ApplyOutcome.Skipped;

        var flights = await ops.Db.DepartureFlightSet
            .Where(f => f.AirlineCode == e.AirlineCode && f.FlightNumber == e.FlightNumber && f.FlightIataDate == e.FlightDate)
            .ToListAsync(ct);
        if (flights.Count == 0)
            return ApplyOutcome.Deferred;

        var destinations = e.Destinations.Append(e.Destination).Where(d => !string.IsNullOrWhiteSpace(d)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (destinations.Count > 0 && flights.Count > 1)
        {
            flights = flights.Where(f => destinations.Contains(f.DestinationAirport) || destinations.Contains(f.NextAirport)).ToList();
            if (flights.Count == 0)
                return ApplyOutcome.Deferred;
        }

        foreach (var flight in flights)
            flight.SetBaggageState(state, e.EventTimeUtc);
        await ops.Db.SaveChangesAsync(ct);
        return ApplyOutcome.Applied;
    }
}

/// <summary>BCM FOM: the departure flight is open for baggage.</summary>
public sealed class FomHandler(BrsOperations ops) : FlightStateHandler(ops, "FOM", "OPEN");

/// <summary>BCM FCM: the departure flight is closed for baggage.</summary>
public sealed class FcmHandler(BrsOperations ops) : FlightStateHandler(ops, "FCM", "CLOSED");

/// <summary>Events of a message type the BRS does not store. They are acknowledged (nothing to wait for) and logged, never dropped silently.</summary>
public sealed class UnsupportedEventHandler<TEvent>(BrsOperations ops, string messageType, string reason) : IParserEventHandler<TEvent>
{
    public string MessageType { get; } = messageType;
    public string Reason { get; } = reason;

    public Task<ApplyOutcome> HandleAsync(TEvent parserEvent, CancellationToken ct)
    {
        ops.Logger.LogInformation("{Type} event not applied to the BRS: {Reason}", MessageType, Reason);
        return Task.FromResult(ApplyOutcome.Skipped);
    }
}
