using Aero.TextMessageParser.Application.Parsers.Messages;
using Aero.TextMessageParser.Application.Persistence;
using Aero.TextMessageParser.Domain;

namespace Aero.TextMessageParser.Application.Services;

public sealed class MessageProcessor<TResult>(
    MessageParser<TResult> parser,
    ITextMessageParserDbContext dbContext,
    ParsedBaggageWriter baggageWriter) : IMessageProcessor
    where TResult : class
{
    public async Task<bool> ProcessAsync(TextMessage message, CancellationToken cancellationToken)
    {
        var result = parser.ProcessMessage(message, dbContext);
        if (result is null)
            return false;

        await baggageWriter.ApplyAsync(message, result, cancellationToken);
        return true;
    }
}
