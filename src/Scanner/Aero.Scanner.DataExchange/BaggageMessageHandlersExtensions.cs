using Aero.Scanner.Contracts.Requests.TextMessages;
using Aero.Scanner.DataExchange.Baggage.Handlers;
using Aero.Scanner.DataExchange.Baggage.Resolvers;

namespace Aero.Scanner.DataExchange;

public static class BaggageMessageHandlersExtensions
{
    /// <summary>The handlers for the baggage messages the Text Message Parser produces (BSM, CHG, DEL, BCM, BUM).</summary>
    public static IServiceCollection AddBaggageMessageHandlers(this IServiceCollection services)
    {
        // Scoped: the handlers use the scoped DbContext.
        services.AddScoped<IBaggageMessageHandler<TextMessageDepartureBagRequest>, BaggageBsmMessageServiceHandler>();
        services.AddScoped<IBaggageMessageHandler<TextMessageDepartureBagChgRequest>, BaggageChgMessageServiceHandler>();
        services.AddScoped<IBaggageMessageHandler<TextMessageDepartureBagDeleteRequest>, BaggageDeleteMessageServiceHandler>();
        services.AddScoped<IBaggageMessageHandler<TextMessageBcmRequest>, BaggageBcmMessageServiceHandler>();
        services.AddScoped<IBaggageMessageHandler<TextMessageBumRequest>, BaggageBumMessageServiceHandler>();

        services.AddScoped<IBaggageMessageHandlerResolver<TextMessageDepartureBagRequest>, BaggageMessageHandlerResolver<TextMessageDepartureBagRequest>>();
        services.AddScoped<IBaggageMessageHandlerResolver<TextMessageDepartureBagChgRequest>, BaggageMessageHandlerResolver<TextMessageDepartureBagChgRequest>>();
        services.AddScoped<IBaggageMessageHandlerResolver<TextMessageDepartureBagDeleteRequest>, BaggageMessageHandlerResolver<TextMessageDepartureBagDeleteRequest>>();
        services.AddScoped<IBaggageMessageHandlerResolver<TextMessageBcmRequest>, BaggageMessageHandlerResolver<TextMessageBcmRequest>>();
        services.AddScoped<IBaggageMessageHandlerResolver<TextMessageBumRequest>, BaggageMessageHandlerResolver<TextMessageBumRequest>>();
        return services;
    }
}
