using Aero.Scanner.DataExchange.Baggage.Handlers;

namespace Aero.Scanner.DataExchange.Baggage.Resolvers;

public interface IBaggageMessageHandlerResolver<T>
{
    IBaggageMessageHandler<T> Resolve();
}
