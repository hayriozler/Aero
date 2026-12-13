using Aero.Scanner.DataExchange.Monitoring;
using Aero.Scanner.DataExchange.TextMessageParserSource;
using Aero.Shared.Messaging;

namespace Aero.Scanner.DataExchange.AeroFlightSource;

public static class AeroFlightSourceExtensions
{
    /// <summary>
    /// The adapter for tenants whose AODB is Aero Flight (REST load at startup, RabbitMQ updates). The services are always
    /// registered, but they act only for a tenant with the FLIGHT interface enabled in TenantInterface. For any other AODB, the
    /// flight interface endpoints (<c>/api/flight-interface</c>) are the way in.
    /// </summary>
    public static IHostApplicationBuilder AddAeroFlightSource(this IHostApplicationBuilder builder)
    {
        builder.Services.AddHttpClient(AeroFlightApiSessions.HttpClientName, client =>
            client.BaseAddress = new Uri("https+http://flight-api"));
        builder.Services.AddSingleton(new AeroFlightClientSettings(builder.Configuration["FlightApi:ClientSecret"]));
        builder.Services.AddSingleton<AeroFlightApiSessions>();
        builder.Services.AddSingleton<AeroFlightLoader>();
        builder.Services.AddSingleton<AeroFlightTenantScopes>();

        // The RabbitMQ connection exists only where it is configured: the Scanner runs without a broker for other AODBs.
        if (!string.IsNullOrWhiteSpace(builder.Configuration.GetConnectionString("rabbitmq")))
            builder.AddRabbitMQClient("rabbitmq");

        builder.Services.AddHostedService<AeroFlightSyncWorker>();
        builder.Services.AddHostedService<AeroFlightUpdatesConsumer>();
        builder.Services.AddFlightUpdateInbox();
        // The parser feed registers the same worker; one runs.
        builder.Services.AddHostedService<InboxWorker>();
        return builder;
    }

    /// <summary>The handler of the Aero Flight updates in the BRS inbox.</summary>
    public static IServiceCollection AddFlightUpdateInbox(this IServiceCollection services) =>
        services.AddInboxMetrics().AddScoped<IInboxHandler, FlightInboxHandler>();
}
