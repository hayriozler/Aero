using Aero.Scanner.DataExchange.Monitoring;
using Aero.Scanner.DataExchange.TextMessageParserSource;
using Aero.Shared.Messaging;

namespace Aero.Scanner.DataExchange.AeroFlightSource;

public static class AeroFlightSourceExtensions
{
    /// <summary>
    /// The adapter for tenants whose AODB is Aero Flight (dataset request over RabbitMQ at startup, RabbitMQ updates). The services are always
    /// registered, but they act only for a tenant with the FLIGHT interface enabled in TenantInterface. For any other AODB, the
    /// flight interface endpoints (<c>/api/flight-interface</c>) are the way in.
    /// </summary>
    public static IHostApplicationBuilder AddAeroFlightSource(this IHostApplicationBuilder builder)
    {
        builder.Services.AddSingleton<IFlightDatasetClient, FlightDatasetClient>();
        builder.Services.AddSingleton<AeroFlightLoader>();
        builder.Services.AddSingleton<AeroFlightTenantScopes>();

        builder.Services.AddHostedService<AeroFlightSyncWorker>();
        builder.Services.AddHostedService<AeroFlightUpdatesConsumer>();
        builder.Services.AddFlightUpdateInbox();
        // The parser source registers the same worker; one runs.
        builder.Services.AddHostedService<InboxWorker>();
        return builder;
    }

    /// <summary>The handler of the Aero Flight updates in the BRS inbox.</summary>
    public static IServiceCollection AddFlightUpdateInbox(this IServiceCollection services) =>
        services.AddInboxMetrics().AddSingleton<LiveFlightChanges>().AddScoped<IInboxHandler, FlightInboxHandler>();
}
