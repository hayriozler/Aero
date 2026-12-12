using Aero.TextMessageParser.Domain;

namespace Aero.TextMessageParser.Application.Parsers.Messages;

/// <summary>A registered parser whose result can be had without knowing its DTO type, see RawMessageParser.</summary>
internal interface IRawMessageHandler : IMessageHandler
{
    ParseResult<object> ParseRaw(TextMessage message);
}
