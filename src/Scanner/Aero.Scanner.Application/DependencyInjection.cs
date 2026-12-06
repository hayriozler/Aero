using Aero.Scanner.Application.Services;
using Aero.Scanner.Application.Services.BaggageMessageResolvers;
using Aero.Scanner.Application.Services.BaggageMessagesHandlers;
using Aero.Scanner.Contracts.Requests.TextMessages;
using Microsoft.Extensions.DependencyInjection;

namespace Aero.Scanner.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddScannerApplication(this IServiceCollection services)
    {
        services.AddScoped<HandlingAssignmentService>();
        services.AddScoped<Flights.IFlightSyncService, Flights.FlightSyncService>();
        return services.InstallMessageHandlers();
    }

    private static IServiceCollection InstallMessageHandlers(this IServiceCollection services)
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
