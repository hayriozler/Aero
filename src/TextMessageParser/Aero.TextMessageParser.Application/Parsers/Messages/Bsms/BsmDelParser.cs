using Aero.TextMessageParser.Domain.ValueObjects;
using Aero.TextMessageParser.Application.Dtos;
using Aero.TextMessageParser.Domain;
using Aero.TextMessageParser.Domain.Elements;

namespace Aero.TextMessageParser.Application.Parsers.Messages.Bsms;

public sealed class BsmDelParser(IReadOnlyDictionary<string, Element> elementMap)
    : BsmParserBase<BagRemovalDto>(new MessageHeader(Consts.BSM, null, Consts.DEL), elementMap)
{
    protected override BagRemovalDto Handle(long messageId, ElementResult[] elementResults)
        => BsmMapper.ToBagRemoval(messageId, elementResults, "BSM DEL");
}
