using Aero.TextMessageParser.Application.Dtos;
using Aero.TextMessageParser.Domain;
using Aero.TextMessageParser.Domain.Elements;
using Aero.TextMessageParser.Domain.ValueObjects;

namespace Aero.TextMessageParser.Application.Parsers.Messages.Bsms;

/// <summary>Baggage Processed Message (RP1745 BPM). Same element table as the BSM.</summary>
public sealed class BpmParser(IReadOnlyDictionary<string, Element> elementMap)
    : BsmParserBase<DepartureBagDto>(new MessageHeader(Consts.BPM, null, null), elementMap)
{
    protected override DepartureBagDto Handle(long messageId, ElementResult[] elementResults)
        => BsmMapper.ToDepartureBag(messageId, elementResults, "BPM");
}
