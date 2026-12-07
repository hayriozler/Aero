using Aero.Scanner.DataExchange.Baggage.Handlers;

namespace Aero.Scanner.DataExchange.Baggage.Resolvers;

public sealed class BaggageMessageHandlerResolver<T>(IServiceProvider serviceProvider)
        : IBaggageMessageHandlerResolver<T>
{
    private readonly IServiceProvider _serviceProvider = serviceProvider;

    public IBaggageMessageHandler<T> Resolve()
    {
        var handlerType = typeof(IBaggageMessageHandler<>).MakeGenericType(typeof(T));

        return (IBaggageMessageHandler<T>)_serviceProvider.GetRequiredService(handlerType);
    }
}
