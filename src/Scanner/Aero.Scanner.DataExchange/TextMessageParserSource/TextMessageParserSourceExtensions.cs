using Aero.Scanner.DataExchange.Monitoring;
using Aero.Scanner.Infrastructure.TextMessageParser;
using Aero.Shared.Messaging;

namespace Aero.Scanner.DataExchange.TextMessageParserSource;

public static class TextMessageParserSourceExtensions
{
    /// <summary>
    /// The poller that pulls baggage and flight events from the Text Message Parser into the BRS database, with the typed client it
    /// uses. It only acts for a tenant that has both the TEXTPARSER and SCANNER interfaces, and only when TextMessageParser:ClientSecret is set.
    /// </summary>
    public static IHostApplicationBuilder AddTextMessageParserSource(this IHostApplicationBuilder builder)
    {
        builder.Services.AddTextMessageParserClient(builder.Configuration);
        builder.Services.AddOptions<TextMessageParserSourceOptions>().Bind(builder.Configuration.GetSection(TextMessageParserSourceOptions.SectionName));
        builder.Services.AddSingleton<TextMessageParserTenantScopes>();
        builder.Services.AddSingleton<ParserFeedPump>();
        builder.Services.AddHostedService<TextMessageParserSyncWorker>();
        builder.Services.AddParsedEventInbox(builder.Configuration);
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
