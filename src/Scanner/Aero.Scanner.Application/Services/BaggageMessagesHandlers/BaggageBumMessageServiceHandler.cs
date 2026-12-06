using Aero.Scanner.Contracts.Requests.TextMessages;

namespace Aero.Scanner.Application.Services.BaggageMessagesHandlers;

public sealed class BaggageBumMessageServiceHandler
    : IBaggageMessageHandler<TextMessageBumRequest>
{
    public Task HandleAsync(TextMessageBumRequest request, CancellationToken cancellationToken) => throw new NotImplementedException();
}
