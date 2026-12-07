using Aero.Scanner.Contracts.Requests.TextMessages;

namespace Aero.Scanner.DataExchange.Baggage.Handlers;

public sealed class BaggageDeleteMessageServiceHandler
    : IBaggageMessageHandler<TextMessageDepartureBagDeleteRequest>
{
    public Task HandleAsync(TextMessageDepartureBagDeleteRequest request, CancellationToken cancellationToken) => throw new NotImplementedException();
}
