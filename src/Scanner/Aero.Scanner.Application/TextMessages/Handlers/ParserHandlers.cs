using Aero.TextMessageParser.Contracts.Responses;

namespace Aero.Scanner.Application.TextMessages.Handlers;

/// <summary>
/// The handler set: one handler per message type of each stream, built in one place so that what the BRS supports can be read here.
/// A type the BRS does not store has an explicit <see cref="UnsupportedEventHandler{TEvent}"/> that says why; a type nobody listed is
/// logged by the dispatcher as unknown.
/// </summary>
/// <remarks>
/// Flight stream: FOM, FCM (applied), DBM (history only on the parser, nothing to do in the BRS).
/// Bag stream (departure and transfer): BSM, BSMCHG, BSMDEL, BUM (applied), BPM (processing data, not stored),
/// BCMFOM, BCMFCM, BCMDBM (the BCMs are on this stream for history; their flight state comes through the flight stream).
/// Arrival bag stream: BSM, BSMCHG, BSMDEL (applied), BPM (processing data, not stored). The routing rule
/// that sends a BSM to the departure or the arrival stream is in the parser (<c>BagMessageRouting</c>): .F and/or .O is departure, .I alone is arrival.
/// </remarks>
public sealed class ParserHandlers(BrsOperations ops)
{
    /// <summary>
    /// The message types of the two bag streams that change no bag: those with an <see cref="UnsupportedEventHandler{TEvent}"/>.
    /// Running any other one again changes bags, so requeueing it has to be confirmed. A test keeps this and the handlers alike.
    /// </summary>
    public static IReadOnlySet<string> BagTypesWithoutEffect { get; } =
        new HashSet<string>(["BPM", "BCMFOM", "BCMFCM", "BCMDBM"], StringComparer.OrdinalIgnoreCase);

    /// <summary>Handlers of the flight stream by message type.</summary>
    public IReadOnlyDictionary<string, IParserEventHandler<FlightEventResponse>> Flight { get; } = Index<FlightEventResponse>(
        new FomHandler(ops), new FcmHandler(ops),
        new UnsupportedEventHandler<FlightEventResponse>(ops, "DBM", "a delete-baggage message is history only; it changes no flight state"));

    /// <summary>Handlers of the departure and transfer bag stream by message type.</summary>
    public IReadOnlyDictionary<string, IParserEventHandler<ParsedMessageResponse>> Bag { get; } = Index<ParsedMessageResponse>(
        new BsmHandler(ops), new BsmChgHandler(ops), new BsmDelHandler(ops), new BumHandler(ops),
        new UnsupportedEventHandler<ParsedMessageResponse>(ops, "BPM", "baggage processing data (.J, .U, .B, .Q) is not stored in the BRS"),
        new UnsupportedEventHandler<ParsedMessageResponse>(ops, "BCMFOM", "the flight state comes through the flight stream (FOM)"),
        new UnsupportedEventHandler<ParsedMessageResponse>(ops, "BCMFCM", "the flight state comes through the flight stream (FCM)"),
        new UnsupportedEventHandler<ParsedMessageResponse>(ops, "BCMDBM", "a delete-baggage message is history only"));

    /// <summary>Handlers of the arrival bag stream by message type.</summary>
    public IReadOnlyDictionary<string, IParserEventHandler<ArrivalBaggageEventResponse>> ArrivalBag { get; } = Index<ArrivalBaggageEventResponse>(
        new ArrivalBsmMessageHandler(ops), new ArrivalBsmChgHandler(ops), new ArrivalBsmDelHandler(ops),
        new UnsupportedEventHandler<ArrivalBaggageEventResponse>(ops, "BPM", "baggage processing data (.J, .U, .B, .Q) is not stored in the BRS"));

    private static Dictionary<string, IParserEventHandler<TEvent>> Index<TEvent>(params IParserEventHandler<TEvent>[] handlers) =>
        handlers.ToDictionary(h => h.MessageType, StringComparer.OrdinalIgnoreCase);
}
