using Aero.ServiceDefaults;
using Yarp.ReverseProxy.Transforms;

namespace Aero.Gateway;

// Every forwarded request gets the shared secret header. A value the client sent is removed first, so a client can never supply it.
// Without a configured secret (development) the header is still removed and nothing is added.
public static class GatewaySecretTransform
{
    public static IReverseProxyBuilder AddGatewaySecretHeader(this IReverseProxyBuilder proxy)
    {
        proxy.AddTransforms(context => context.AddRequestTransform(transform =>
        {
            var settings = transform.HttpContext.RequestServices.GetRequiredService<GatewayTrustSettings>();
            ApplyHeader(transform.ProxyRequest.Headers, settings);
            return ValueTask.CompletedTask;
        }));
        return proxy;
    }

    internal static void ApplyHeader(System.Net.Http.Headers.HttpRequestHeaders headers, GatewayTrustSettings settings)
    {
        headers.Remove(GatewayTrustSettings.HeaderName);
        if (!string.IsNullOrEmpty(settings.SharedSecret))
            headers.TryAddWithoutValidation(GatewayTrustSettings.HeaderName, settings.SharedSecret);
    }
}
