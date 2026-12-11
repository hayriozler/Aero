using Aero.TextMessageParser.Domain.ValueObjects;
using Aero.TextMessageParser.Application.Dtos;
using Aero.TextMessageParser.Domain;
using Aero.TextMessageParser.Domain.Elements;

namespace Aero.TextMessageParser.Application.Parsers.Messages.Bsms;

public sealed class BsmChgParser(IReadOnlyDictionary<string, Element> elementMap)
    : BsmParserBase<DepartureBagDto>(new MessageHeader(Consts.BSM, null, Consts.CHG), elementMap)
{
    protected override DepartureBagDto Handle(long messageId, ElementResult[] elementResults)
        => BsmMapper.ToDepartureBag(messageId, elementResults, "BSM CHG");
}
