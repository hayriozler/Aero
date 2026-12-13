using Aero.TextMessageParser.Application.Parsers;
using Aero.TextMessageParser.Application.Parsers.Messages;
using Aero.TextMessageParser.Domain;

namespace Aero.TextMessageParser.Application.Services;

/// <summary>
/// Parses the raw text of one message and only returns the result: nothing is stored, no error rows are written and no bag
/// changes (processing does that through <see cref="MessageParserExtensions.ProcessMessage"/>).
/// </summary>
public sealed class RawMessageParser(IReadOnlyDictionary<string, IMessageHandler> handlers)
{
    /// <summary>The value is the DTO of the message type (DepartureBagDto, BagRemovalDto or BcmDto).</summary>
    public ParseResult<object> Parse(TextMessage message) =>
        handlers.TryGetValue(message.Header.RoutingKey, out var handler) && handler is IRawMessageHandler parser
            ? parser.ParseRaw(message)
            : ParseResult<object>.Failure(ParseError.ForMessage(ErrorCodes.NO_MSG_REGISTERED_HANDLER,
                $"No handler registered for message type {message.Header.RoutingKey}"));
}
