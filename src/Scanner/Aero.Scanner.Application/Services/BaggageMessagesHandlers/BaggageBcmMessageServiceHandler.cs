using Aero.Scanner.Contracts.Requests.TextMessages;

namespace Aero.Scanner.Application.Services.BaggageMessagesHandlers;

public sealed class BaggageBcmMessageServiceHandler
    : IBaggageMessageHandler<TextMessageBcmRequest>
{
    public Task HandleAsync(TextMessageBcmRequest request, CancellationToken cancellationToken) => throw new NotImplementedException();
}
