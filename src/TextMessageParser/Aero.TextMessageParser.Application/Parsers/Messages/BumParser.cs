using Aero.TextMessageParser.Application.Dtos;
using Aero.TextMessageParser.Application.Parsers.Messages.Bsms;
using Aero.TextMessageParser.Domain;
using Aero.TextMessageParser.Domain.Elements;
using Aero.TextMessageParser.Domain.ValueObjects;

namespace Aero.TextMessageParser.Application.Parsers.Messages;

public sealed class BumParser(IReadOnlyDictionary<string, Element> elementMap)
    : MessageParser<BagRemovalDto>(new MessageHeader(Consts.BUM, null, null), elementMap)
{
    public override IReadOnlyList<ElementSequence> ElementSequences { get; } =
    [
        new(Consts.V, ElementRequirement.Mandatory,   IsMultiple: false, OrderRank: 0),
        new(Consts.K, ElementRequirement.Optional,    IsMultiple: false, OrderRank: 1),
        new(Consts.F, ElementRequirement.Mandatory, IsMultiple: false, OrderRank: 1),
        new(Consts.U, ElementRequirement.Optional,    IsMultiple: true),
        new(Consts.N, ElementRequirement.Mandatory,   IsMultiple: true),
        new(Consts.I, ElementRequirement.Optional, IsMultiple: false),
        new(Consts.O, ElementRequirement.Optional, IsMultiple: true),
        new(Consts.Q, ElementRequirement.Conditional, IsMultiple: true),
        new(Consts.S, ElementRequirement.Optional,    IsMultiple: true),
        new(Consts.H, ElementRequirement.Optional,    IsMultiple: false),
        new(Consts.W, ElementRequirement.Optional,    IsMultiple: false),
        new(Consts.P, ElementRequirement.Conditional, IsMultiple: true),
        new(Consts.Y, ElementRequirement.Optional,    IsMultiple: false),
        new(Consts.C, ElementRequirement.Optional,    IsMultiple: false),
        new(Consts.L, ElementRequirement.Optional,    IsMultiple: false),
        new(Consts.T, ElementRequirement.Optional,    IsMultiple: false),
        new(Consts.E, ElementRequirement.Optional,    IsMultiple: true),
        new(Consts.R, ElementRequirement.Optional,    IsMultiple: true),
        new(Consts.X, ElementRequirement.Optional,    IsMultiple: false),
    ];

    protected override BagRemovalDto Handle(long messageId, ElementResult[] elementResults)
        => BsmMapper.ToBagRemoval(messageId, elementResults, "BUM");

    protected override ParseError? ValidateResults(IReadOnlyList<ElementResult> results)
        => FlightRules.RequireOutboundDestination(results);
}
