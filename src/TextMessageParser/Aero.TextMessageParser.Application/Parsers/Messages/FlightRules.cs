using Aero.TextMessageParser.Domain;
using Aero.TextMessageParser.Domain.Elements;

namespace Aero.TextMessageParser.Application.Parsers.Messages;

internal static class FlightRules
{
    public static ParseError? RequireOutboundDestination(IEnumerable<ElementResult> results)
    {
        foreach (var result in results)
            if (result.Element is OutboundFlightElement { Destination.Length: 0 })
                return ParseError.ForElement(ErrorCodes.OUTBOUND_FLIGHT_NOT_CORRECT, "OutboundFlightElement destination is required in this message", ".F");
        return null;
    }

    /// <summary>RP1745 4.7.3/4.8: .F is required unless the baggage is terminating (source 'X'); terminating baggage needs .I.</summary>
    public static ParseError? RequireFlightsForSource(IReadOnlyList<ElementResult> results)
    {
        var terminating = results.Any(r => r.Element is BaggageSourceElement { BaggageSourceIndicator: 'X' });
        var hasOutbound = results.Any(r => r.Element is OutboundFlightElement);
        var hasInbound = results.Any(r => r.Element is InboundFlightElement);
        if (!terminating && !hasOutbound)
            return ParseError.ForMessage(ErrorCodes.OUTBOUND_FLIGHT_NOT_CORRECT,
                "Mandatory element '.F' is missing (it is required unless the baggage is terminating, source indicator X)");
        if (terminating && !hasInbound)
            return ParseError.ForMessage(ErrorCodes.INBOUND_FLIGHT_MISSING,
                "Mandatory element '.I' is missing for terminating baggage (source indicator X)");
        return null;
    }
}
