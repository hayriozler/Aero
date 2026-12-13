using Aero.Scanner.DataExchange.Monitoring;
using Aero.Shared.Messaging;

namespace Aero.Scanner.DataExchange.TextMessageParserSource;

public static class TextMessageParserSourceExtensions
{
    /// <summary>
    /// The RabbitMQ consumers that take the baggage and flight events of the Text Message Parser into the BRS inbox. They act
    /// only for a tenant that has both the TEXTPARSER and SCANNER interfaces, and only when the host has a RabbitMQ connection.
    /// </summary>
    public static IHostApplicationBuilder AddTextMessageParserSource(this IHostApplicationBuilder builder)
    {
        builder.Services.AddSingleton<TextMessageParserTenantScopes>();
        builder.Services.AddHostedService<BaggageMessageConsumers>();
        builder.Services.AddParsedEventInbox(builder.Configuration);
        // The Aero Flight source registers the same worker; one runs.
        builder.Services.AddHostedService<InboxWorker>();
        return builder;
    }

    /// <summary>
    /// The handler of the parser events in the BRS inbox and the inbox settings (section <c>Inbox</c>). The inbox itself comes with
    /// the Scanner infrastructure.
    /// </summary>
    public static IServiceCollection AddParsedEventInbox(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<InboxOptions>().Bind(configuration.GetSection(InboxWorkerOptions.SectionName));
        services.AddOptions<InboxWorkerOptions>().Bind(configuration.GetSection(InboxWorkerOptions.SectionName));
        services.AddScoped<IInboxHandler, ParsedEventInboxHandler>();
        services.AddInboxMetrics();
        return services;
    }
}
