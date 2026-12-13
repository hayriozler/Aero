using Aero.Scanner.Application.Flights;
using Aero.Scanner.Application.Interfaces;
using Aero.Scanner.Application.TextMessages.Handlers;
using Aero.Scanner.Application.Tracking;
using Aero.TextMessageParser.Contracts.Responses;
using Microsoft.Extensions.Logging;

namespace Aero.Scanner.Application.TextMessages;

/// <summary>What happened to one event of the parser.</summary>
public enum ApplyOutcome
{
    /// <summary>It changed (or confirmed) the Scanner data.</summary>
    Applied,
    /// <summary>The Scanner has nothing to do with it (a message type it does not store, or data it cannot use). It is done with.</summary>
    Skipped,
    /// <summary>The flight it is about is not in the Scanner yet. It has to be applied again once that flight is there.</summary>
    Deferred,
    /// <summary>Its flight is there, the bag it is about is not yet. It has to be applied again once that bag is there.</summary>
    DeferredForBag
}

public interface IParsedMessageApplier
{
    /// <summary>Applies a flight event (BCM FOM / FCM) to the departure flight (the baggage state). Saves.</summary>
    Task<ApplyOutcome> ApplyFlightEventAsync(FlightEventResponse flightEvent, CancellationToken ct);

    /// <summary>Applies a departure or transfer bag event (BSM, BSM CHG, BSM DEL, BUM) to the departure bag, its passenger and the bag history. Saves.</summary>
    Task<ApplyOutcome> ApplyBagEventAsync(ParsedMessageResponse bagEvent, CancellationToken ct);

    /// <summary>Applies an arrival (inbound-only) bag event (BSM, BSM CHG, BSM DEL) to the arrival bag of the matching arrival flight, its passenger and the bag history. Saves.</summary>
    Task<ApplyOutcome> ApplyArrivalBagEventAsync(ArrivalBaggageEventResponse bagEvent, CancellationToken ct);
}

/// <summary>
/// Writes the events of the Text Message Parser into the BRS (Scanner) tables by handing each event to the handler of its message type
/// (<see cref="ParserHandlers"/>). Every call can be repeated for the same event (delivery is at-least-once), also
/// long after it was saved, and gives the same result: flights and bags are looked up by their business key, the data is set rather than
/// added, the baggage state ignores a message older than the one it holds, and a tracking event is written once per text message, tag,
/// event type and flight. A message type without a handler is logged and skipped, so a new type is never lost silently.
/// </summary>
public sealed class ParsedMessageApplier(
    IScannerDbContext db, TrackingRecorder tracking, ITenantTimeZone timeZone, ILogger<ParsedMessageApplier> logger)
    : IParsedMessageApplier
{
    private readonly ParserHandlers _handlers = new(new BrsOperations(db, tracking, timeZone, logger));

    public Task<ApplyOutcome> ApplyFlightEventAsync(FlightEventResponse flightEvent, CancellationToken ct) =>
        DispatchAsync(_handlers.Flight, "flight", flightEvent.MessageType, flightEvent.Id, flightEvent, ct);

    public Task<ApplyOutcome> ApplyBagEventAsync(ParsedMessageResponse bagEvent, CancellationToken ct) =>
        DispatchAsync(_handlers.Bag, "bag", bagEvent.MessageType, bagEvent.Id, bagEvent, ct);

    public Task<ApplyOutcome> ApplyArrivalBagEventAsync(ArrivalBaggageEventResponse bagEvent, CancellationToken ct) =>
        DispatchAsync(_handlers.ArrivalBag, "arrival bag", bagEvent.MessageType, bagEvent.Id, bagEvent, ct);

    private async Task<ApplyOutcome> DispatchAsync<TEvent>(IReadOnlyDictionary<string, IParserEventHandler<TEvent>> handlers, string feed,
        string messageType, long eventId, TEvent parserEvent, CancellationToken ct)
    {
        if (handlers.TryGetValue(messageType, out var handler))
            return await handler.HandleAsync(parserEvent, ct);
        logger.LogWarning("The {Feed} stream has an event {EventId} of message type {Type}, which the BRS has no handler for; it is skipped without being applied.",
            feed, eventId, messageType);
        return ApplyOutcome.Skipped;
    }
}
