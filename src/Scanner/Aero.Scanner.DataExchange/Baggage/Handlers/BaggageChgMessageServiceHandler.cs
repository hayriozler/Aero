using Aero.Scanner.Contracts.Requests.TextMessages;

namespace Aero.Scanner.DataExchange.Baggage.Handlers;

public sealed class BaggageChgMessageServiceHandler : IBaggageMessageHandler<TextMessageDepartureBagChgRequest>
{
    public Task HandleAsync(TextMessageDepartureBagChgRequest request, CancellationToken cancellationToken) => throw new NotImplementedException();
}
