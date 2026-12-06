using Aero.Scanner.Contracts.Requests.TextMessages;

namespace Aero.Scanner.Application.Services.BaggageMessagesHandlers;

public sealed class BaggageDeleteMessageServiceHandler
    : IBaggageMessageHandler<TextMessageDepartureBagDeleteRequest>
{
    public Task HandleAsync(TextMessageDepartureBagDeleteRequest request, CancellationToken cancellationToken) => throw new NotImplementedException();
}
