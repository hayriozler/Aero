using Aero.Scanner.Contracts.Requests.TextMessages;

namespace Aero.Scanner.DataExchange.Baggage.Handlers;

public sealed class BaggageBcmMessageServiceHandler
    : IBaggageMessageHandler<TextMessageBcmRequest>
{
    public Task HandleAsync(TextMessageBcmRequest request, CancellationToken cancellationToken) => throw new NotImplementedException();
}
