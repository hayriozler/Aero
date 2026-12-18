using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Aero.ServiceDefaults;

// Components reach the Flight API through the gateway. The gateway's flight route is /flight/{**remainder}, so every
// call gets that prefix. Both values come from configuration (FlightApi:BaseAddress, FlightApi:PathPrefix).
public static class FlightApiGateway
{
    public const string DefaultBaseAddress = "https+http://api-gateway";
    public const string DefaultPathPrefix = "/flight";

    public static Uri BaseAddress(IConfiguration configuration)
    {
        var value = configuration["FlightApi:BaseAddress"];
        return new Uri(string.IsNullOrWhiteSpace(value) ? DefaultBaseAddress : value);
    }

    public static string PathPrefix(IConfiguration configuration)
    {
        var value = configuration["FlightApi:PathPrefix"];
        return NormalizePrefix(string.IsNullOrWhiteSpace(value) ? DefaultPathPrefix : value);
    }

    public static IHttpClientBuilder AddFlightApiGatewayPrefix(this IHttpClientBuilder builder, IConfiguration configuration)
    {
        var prefix = PathPrefix(configuration);
        return builder.AddHttpMessageHandler(() => new PathPrefixHandler(prefix));
    }

    public static IServiceCollection AddFlightApiGatewayPrefixToAllClients(this IServiceCollection services, IConfiguration configuration)
    {
        var prefix = PathPrefix(configuration);
        services.ConfigureHttpClientDefaults(http => http.AddHttpMessageHandler(() => new PathPrefixHandler(prefix)));
        return services;
    }

    internal static string NormalizePrefix(string prefix)
    {
        var trimmed = prefix.Trim().Trim('/');
        return trimmed.Length == 0 ? string.Empty : "/" + trimmed;
    }
}

// The resilience handler in front of this one can send the same request again, so the prefix is added only once per request.
public sealed class PathPrefixHandler(string prefix) : DelegatingHandler
{
    private static readonly HttpRequestOptionsKey<bool> _applied = new("Aero.PathPrefixApplied");

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (prefix.Length > 0 && request.RequestUri is { IsAbsoluteUri: true } uri && !request.Options.TryGetValue(_applied, out _))
        {
            request.RequestUri = new Uri(uri.GetLeftPart(UriPartial.Authority) + prefix + uri.PathAndQuery);
            request.Options.Set(_applied, true);
        }
        return base.SendAsync(request, cancellationToken);
    }
}
