using Aero.TextMessageParser.Domain;
using Aero.TextMessageParser.Domain.Elements;

namespace Aero.TextMessageParser.Application.Parsers.Messages.Bcms;

public sealed class BcmFomParser(IReadOnlyDictionary<string, Element> elementMap)
    : BcmParserBase(Consts.FOM, elementMap);
