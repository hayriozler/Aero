using Aero.TextMessageParser.Domain;
using Aero.TextMessageParser.Domain.Elements;
using Aero.TextMessageParser.Domain.ValueObjects;

namespace Aero.TextMessageParser.Application.Parsers.Messages.Bsms;

public abstract class BsmParserBase<TResult>(
    MessageHeader header,
    IReadOnlyDictionary<string, Element> elementMap)
    : MessageParser<TResult>(header, elementMap)
    where TResult : class
{
    public override IReadOnlyList<ElementSequence> ElementSequences { get; } =
    [
        new(Consts.V, ElementRequirement.Mandatory,   IsMultiple: false, OrderRank: 0),
        new(Consts.I, ElementRequirement.Conditional, IsMultiple: true,  OrderRank: 1),
        new(Consts.F, ElementRequirement.Conditional, IsMultiple: false, OrderRank: 1),
        new(Consts.O, ElementRequirement.Conditional, IsMultiple: true,  OrderRank: 1),
        new(Consts.N, ElementRequirement.Mandatory,   IsMultiple: true,  OrderRank: 2),
        new(Consts.D, ElementRequirement.Optional,    IsMultiple: false),
        new(Consts.P, ElementRequirement.Conditional, IsMultiple: true),
        new(Consts.S, ElementRequirement.Conditional, IsMultiple: false),
        new(Consts.W, ElementRequirement.Optional,    IsMultiple: false),
        new(Consts.H, ElementRequirement.Optional,    IsMultiple: false),
        new(Consts.G, ElementRequirement.Optional,    IsMultiple: true),
        new(Consts.Y, ElementRequirement.Optional,    IsMultiple: false),
        new(Consts.C, ElementRequirement.Optional,    IsMultiple: false),
        new(Consts.L, ElementRequirement.Optional,    IsMultiple: false),
        new(Consts.T, ElementRequirement.Optional,    IsMultiple: false),
        new(Consts.K, ElementRequirement.Optional,    IsMultiple: false),
        new(Consts.E, ElementRequirement.Optional,    IsMultiple: true),
        new(Consts.R, ElementRequirement.Optional,    IsMultiple: true),
        new(Consts.X, ElementRequirement.Optional,    IsMultiple: false),
    ];

    // RP1745 4.5/4.7.3: .F is mandatory for originating and transfer baggage and is not used for terminating
    // baggage (source indicator X); 4.8: .I is mandatory for terminating baggage.
    protected override ParseError? ValidateResults(IReadOnlyList<ElementResult> results)
        => FlightRules.RequireOutboundDestination(results) ?? FlightRules.RequireFlightsForSource(results);
}
