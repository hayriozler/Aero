using Aero.TextMessageParser.Contracts.Responses;

namespace Aero.Scanner.Application.TextMessages;

/// <summary>
/// The Text Message Parser API as the Scanner uses it: the feeds of parsed bag events, arrival bag events and flight events of one
/// tenant, and the acknowledgements. Implemented in Infrastructure as a typed HttpClient. A call fails with an
/// <see cref="HttpRequestException"/> when the parser is down or refuses the request; callers retry later.
/// </summary>
public interface ITextMessageParserClient
{
    /// <summary>Unconsumed bag events of the departure and transfer side (GET /api/parsedmessages) with an id above <paramref name="afterId"/>, in id order.</summary>
    Task<IReadOnlyList<ParsedMessageResponse>> GetBagEventsAsync(string tenantId, long afterId, int limit, CancellationToken ct);

    /// <summary>Unconsumed flight events (GET /api/flightevents) with an id above <paramref name="afterId"/>, in id order.</summary>
    Task<IReadOnlyList<FlightEventResponse>> GetFlightEventsAsync(string tenantId, long afterId, int limit, CancellationToken ct);

    /// <summary>Unconsumed arrival (inbound-only) bag events (GET /api/arrivalbaggageevents) with an id above <paramref name="afterId"/>, in id order.</summary>
    Task<IReadOnlyList<ArrivalBaggageEventResponse>> GetArrivalBagEventsAsync(string tenantId, long afterId, int limit, CancellationToken ct);

    /// <summary>Acknowledges bag events (POST /api/parsedmessages/consumed). Returns how many the parser changed.</summary>
    Task<int> AcknowledgeBagEventsAsync(string tenantId, IReadOnlyCollection<long> ids, CancellationToken ct);

    /// <summary>Acknowledges flight events (POST /api/flightevents/consumed). Returns how many the parser changed.</summary>
    Task<int> AcknowledgeFlightEventsAsync(string tenantId, IReadOnlyCollection<long> ids, CancellationToken ct);

    /// <summary>Acknowledges arrival bag events (POST /api/arrivalbaggageevents/consumed). Returns how many the parser changed.</summary>
    Task<int> AcknowledgeArrivalBagEventsAsync(string tenantId, IReadOnlyCollection<long> ids, CancellationToken ct);
}
