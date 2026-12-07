using Aero.Scanner.Contracts.Requests.TextMessages;

namespace Aero.Scanner.DataExchange.Baggage.Handlers;

public sealed class BaggageBumMessageServiceHandler
    : IBaggageMessageHandler<TextMessageBumRequest>
{
    public Task HandleAsync(TextMessageBumRequest request, CancellationToken cancellationToken) => throw new NotImplementedException();
}
