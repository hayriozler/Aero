using Aero.TextMessageParser.Domain;

namespace Aero.TextMessageParser.Application.Services;

public interface IMessageProcessor
{
    Task<bool> ProcessAsync(TextMessage message, CancellationToken cancellationToken);
}
