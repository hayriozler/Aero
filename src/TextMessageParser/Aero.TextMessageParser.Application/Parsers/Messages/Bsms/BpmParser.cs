using Aero.TextMessageParser.Application.Dtos;
using Aero.TextMessageParser.Domain;
using Aero.TextMessageParser.Domain.Elements;
using Aero.TextMessageParser.Domain.ValueObjects;

namespace Aero.TextMessageParser.Application.Parsers.Messages.Bsms;

/// <summary>
/// Baggage Processed Message (RP1745 section 5). BPM has its own element table (5.5): .V .K .J .F .U .N .B .Q .I .O
/// .S .W .P .Y .C .L .E .R .X. It has no .D/.G/.H/.T. Except for .V, .K and .J every element may repeat (5.6), and
/// the .F/.U/.N/.B/.Q/.S/.P... groups repeat, so only .V, .K and .J are order-constrained.
/// </summary>
public sealed class BpmParser(IReadOnlyDictionary<string, Element> elementMap)
    : MessageParser<DepartureBagDto>(new MessageHeader(Consts.BPM, null, null), elementMap)
{
    public override IReadOnlyList<ElementSequence> ElementSequences { get; } =
    [
        new(Consts.V, ElementRequirement.Mandatory,   IsMultiple: false, OrderRank: 0),
        new(Consts.K, ElementRequirement.Optional,    IsMultiple: false, OrderRank: 1),
        new(Consts.J, ElementRequirement.Optional,    IsMultiple: false, OrderRank: 1),
        new(Consts.F, ElementRequirement.Conditional, IsMultiple: true),
        new(Consts.U, ElementRequirement.Optional,    IsMultiple: true),
        new(Consts.N, ElementRequirement.Conditional, IsMultiple: true),
        new(Consts.B, ElementRequirement.Conditional, IsMultiple: true),
        new(Consts.Q, ElementRequirement.Conditional, IsMultiple: true),
        new(Consts.I, ElementRequirement.Optional,    IsMultiple: true),
        new(Consts.O, ElementRequirement.Optional,    IsMultiple: true),
        new(Consts.S, ElementRequirement.Optional,    IsMultiple: true),
        new(Consts.W, ElementRequirement.Optional,    IsMultiple: true),
        new(Consts.P, ElementRequirement.Optional,    IsMultiple: true),
        new(Consts.Y, ElementRequirement.Optional,    IsMultiple: true),
        new(Consts.C, ElementRequirement.Optional,    IsMultiple: true),
        new(Consts.L, ElementRequirement.Conditional, IsMultiple: true),
        new(Consts.E, ElementRequirement.Optional,    IsMultiple: true),
        new(Consts.R, ElementRequirement.Optional,    IsMultiple: true),
        new(Consts.X, ElementRequirement.Optional,    IsMultiple: true),
    ];

    protected override DepartureBagDto Handle(long messageId, ElementResult[] elementResults)
    {
        ElementResult[] inMessageOrder = [.. elementResults.OrderBy(r => r.Position)];
        // The outer values describe the message as a whole; what is stored comes from Bags.
        return BsmMapper.ToDepartureBag(messageId, inMessageOrder, "BPM") with { Bags = BpmGroups.Split(messageId, inMessageOrder) };
    }

    // 5.7.4: either .N or .B must be included (5.9.4 container-to-container moves carry only .U elements).
    // 5.7.5: .Q is mandatory if .U is present (the spec's own examples 5.9.3 and 5.9.8-5.9.10 omit it; the text wins).
    protected override ParseError? ValidateResults(IReadOnlyList<ElementResult> results)
    {
        var hasU = results.Any(r => r.Element is ElementU);
        var hasBags = results.Any(r => r.Element is BagTagElement or ElementB);
        var hasQ = results.Any(r => r.Element is ElementQ);
        if (!hasBags && !hasU)
            return ParseError.ForMessage(ErrorCodes.BAGGAGE_DETAILS_REQUIRED,
                "BPM needs a .N or .B element (or .U elements for a container move)");
        if (hasU && hasBags && !hasQ)
            return ParseError.ForMessage(ErrorCodes.LOAD_SEQUENCE_REQUIRED,
                "Mandatory element '.Q' is missing: .Q is required when .U is present");
        return FlightRules.RequireOutboundDestination(results);
    }
}
