using Aero.TextMessageParser.Domain;
using Aero.TextMessageParser.Domain.Elements;

namespace Aero.TextMessageParser.Application.Parsers.Messages.Bcms;

public sealed class BcmFcmParser(IReadOnlyDictionary<string, Element> elementMap)
    : BcmParserBase(Consts.FCM, elementMap)
{
    public override IReadOnlyList<ElementSequence> ElementSequences { get; } =
    [
        new(Consts.V, ElementRequirement.Mandatory, IsMultiple: false),
        new(Consts.F, ElementRequirement.Mandatory, IsMultiple: false),
    ];
}
