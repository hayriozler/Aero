namespace Aero.Scanner.DataExchange.Baggage.Handlers;

public interface IBaggageMessageHandler<in TRequest>
{
    Task HandleAsync(TRequest request, CancellationToken cancellationToken);
}
