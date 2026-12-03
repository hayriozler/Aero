using Aero.Scanner.Contracts.Requests.TextMessages;

namespace Aero.Scanner.Api.Services.BaggageMessagesHandlers;

public sealed class BaggageChgMessageServiceHandler : IBaggageMessageHandler<TextMessageDepartureBagChgRequest>
{
    public Task HandleAsync(TextMessageDepartureBagChgRequest request, CancellationToken cancellationToken) => throw new NotImplementedException();
}
