using Aero.Scanner.Application.TextMessages;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Aero.Scanner.Infrastructure.TextMessageParser;

public static class TextMessageParserClientExtensions
{
    /// <summary>
    /// Registers <see cref="ITextMessageParserClient"/> as a typed HttpClient. The address and the client app come from the
    /// <c>TextMessageParser</c> configuration section; service discovery and the standard resilience handler (retry, circuit
    /// breaker, timeouts) are the defaults of <c>AddServiceDefaults</c>, which the host calls. The client is transient: resolve it
    /// from a scope, not into a singleton.
    /// </summary>
    public static IServiceCollection AddTextMessageParserClient(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<TextMessageParserClientOptions>().Bind(configuration.GetSection(TextMessageParserClientOptions.SectionName));
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<TextMessageParserSessions>();
        services.AddHttpClient<ITextMessageParserClient, TextMessageParserClient>((sp, client) =>
            client.BaseAddress = new Uri(sp.GetRequiredService<IOptions<TextMessageParserClientOptions>>().Value.BaseUrl));
        return services;
    }
}
