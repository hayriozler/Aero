using Aero.TextMessageParser.Application.Dtos;
using Aero.TextMessageParser.Domain;
using Aero.TextMessageParser.Domain.Elements;
using Aero.TextMessageParser.Domain.ValueObjects;

namespace Aero.TextMessageParser.Application.Parsers.Messages.Bcms;

public abstract class BcmParserBase(
    string secondaryIdentifier,
    IReadOnlyDictionary<string, Element> elementMap)
    : MessageParser<BcmDto>(new MessageHeader(Consts.BCM, secondaryIdentifier, null), elementMap)
{
    private readonly string _subType = char.ToUpperInvariant(secondaryIdentifier[0]) + secondaryIdentifier[1..].ToLowerInvariant();

    public override IReadOnlyList<ElementSequence> ElementSequences { get; } =
    [
        new(Consts.V, ElementRequirement.Mandatory, IsMultiple: false),
        new(Consts.F, ElementRequirement.Mandatory, IsMultiple: false),
        new(Consts.H, ElementRequirement.Optional,  IsMultiple: false),
        new(Consts.R, ElementRequirement.Optional,  IsMultiple: true),
    ];

    protected override BcmDto Handle(long messageId, ElementResult[] elementResults)
    {
        char? ackRequest = null;
        char? sourceIndicator = null;
        var sourceAirport = string.Empty;
        var airlineCode = string.Empty;
        var flightNumber = string.Empty;
        var flightIataDate = string.Empty;
        string? partNumber = null;
        string? destination = null;

        foreach (var result in elementResults)
        {
            switch (result.Element)
            {
                case OutboundFlightElement f:
                    airlineCode = f.AirlineCode;
                    flightNumber = f.FlightNumber;
                    flightIataDate = f.FlightDate;
                    destination = string.IsNullOrWhiteSpace(f.Destination) ? null : f.Destination.ToUpperInvariant();
                    break;
                case BaggageSourceElement v:
                    ackRequest = v.AckRequest;
                    sourceIndicator = v.BaggageSourceIndicator;
                    sourceAirport = v.AirportCode;
                    partNumber = v.PartNumber;
                    break;
            }
        }

        return new BcmDto(
            messageId, _subType, ackRequest, sourceIndicator, sourceAirport,
            airlineCode, flightNumber, flightIataDate, partNumber, destination);
    }
}
