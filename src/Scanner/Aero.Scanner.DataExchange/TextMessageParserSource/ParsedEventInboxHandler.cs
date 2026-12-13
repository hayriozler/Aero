using System.Text.Json;
using Aero.Scanner.Application.TextMessages;
using Aero.Shared.Contracts.Messaging;
using Aero.Shared.Messaging;
using Aero.TextMessageParser.Contracts.Responses;

namespace Aero.Scanner.DataExchange.TextMessageParserSource;

/// <summary>
/// Applies a parser event from the inbox with <see cref="IParsedMessageApplier"/>. An event whose flight is missing waits and holds
/// back the later ones of its flight and date; one whose bag is missing waits without holding back, because the BSM that brings the
/// bag can be behind it. Both give up <see cref="DaysKeptAfterFlight"/> days after the flight date.
/// </summary>
internal sealed class ParsedEventInboxHandler(IParsedMessageApplier applier, IInboxStore inbox) : IInboxHandler
{
    public const int DaysKeptAfterFlight = 7;

    public bool CanHandle(string type, int version) =>
        version == ParserEnvelopes.Version
        && type is MessageTypes.DepartureBaggage or MessageTypes.ArrivalBaggage or MessageTypes.FlightState;

    public Task<InboxResult> HandleAsync(MessageEnvelope message, CancellationToken ct) => message.Type switch
    {
        MessageTypes.DepartureBaggage => DepartureAsync(Read<ParsedMessageResponse>(message), ct),
        MessageTypes.ArrivalBaggage => ArrivalAsync(Read<ArrivalBaggageEventResponse>(message), ct),
        _ => FlightStateAsync(Read<FlightEventResponse>(message), ct)
    };

    private async Task<InboxResult> DepartureAsync(ParsedMessageResponse e, CancellationToken ct)
    {
        var outcome = await applier.ApplyBagEventAsync(e, ct);
        if (outcome == ApplyOutcome.Applied && BringsBags(e.MessageType))
            await inbox.WakeAsync([.. e.BagTags.Select(InboxKeys.BagWait)], ct);
        return Result(outcome, MessageStreams.Departure, e.AirlineCode, e.FlightNumber, e.BagTags.FirstOrDefault(), e.FlightDay, e.CreatedAtUtc);
    }

    private async Task<InboxResult> ArrivalAsync(ArrivalBaggageEventResponse e, CancellationToken ct)
    {
        var outcome = await applier.ApplyArrivalBagEventAsync(e, ct);
        if (outcome == ApplyOutcome.Applied && BringsBags(e.MessageType))
            await inbox.WakeAsync(InboxKeys.BagWait(e.TagNumber), ct);
        return Result(outcome, MessageStreams.Arrival, e.AirlineCode, e.FlightNumber, e.TagNumber, e.FlightDay, e.CreatedAtUtc);
    }

    private async Task<InboxResult> FlightStateAsync(FlightEventResponse e, CancellationToken ct)
    {
        var outcome = await applier.ApplyFlightEventAsync(e, ct);
        return Result(outcome, MessageStreams.Departure, e.AirlineCode, e.FlightNumber, tag: null, e.FlightDay, e.CreatedAtUtc);
    }

    private static bool BringsBags(string messageType) =>
        string.Equals(messageType, "BSM", StringComparison.OrdinalIgnoreCase)
        || string.Equals(messageType, "BSMCHG", StringComparison.OrdinalIgnoreCase);

    // Without a full flight date the day the parser received the message stands in for it.
    private static InboxResult Result(ApplyOutcome outcome, string direction, string airline, string number, string? tag,
        DateOnly? flightDay, DateTime createdAtUtc)
    {
        if (outcome == ApplyOutcome.Applied)
            return InboxResult.Done;
        if (outcome == ApplyOutcome.Skipped)
            return InboxResult.Skipped;

        var expires = new DateTimeOffset((flightDay ?? DateOnly.FromDateTime(createdAtUtc))
            .AddDays(DaysKeptAfterFlight).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        return outcome == ApplyOutcome.DeferredForBag && tag is not null
            ? InboxResult.Wait(InboxKeys.BagWait(tag), blocksOrderingKey: false, expires)
            : InboxResult.Wait(InboxKeys.FlightWait(direction, airline, number), blocksOrderingKey: true, expires);
    }

    private static T Read<T>(MessageEnvelope message) where T : class =>
        message.Data.Deserialize<T>(JsonSerializerOptions.Web)
        ?? throw new JsonException($"The data of message {message.MessageId} is empty.");
}
