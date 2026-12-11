using Aero.Scanner.Infrastructure.TextMessageParser;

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
        return builder;
    }
}
