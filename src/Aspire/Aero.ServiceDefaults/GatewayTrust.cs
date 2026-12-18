using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Aero.ServiceDefaults;

// The APIs accept calls only from the gateway. The gateway adds a shared secret in a header to every request it forwards
// (and removes any value a client sent). An API with the switch on answers 403 to any request without the right value.
// Configuration (section "Gateway"):
//   Gateway:RequireHeader  true or false. Default: true, except in the Development environment (false).
//   Gateway:SharedSecret   the secret. Environment variable Gateway__SharedSecret. Never put it in a file in the repository.
// A service with RequireHeader on and no secret refuses to start.
public sealed class GatewayTrustSettings
{
    public const string HeaderName = "X-Aero-Gateway";

    public bool RequireHeader { get; init; }

    public string? SharedSecret { get; init; }

    public static GatewayTrustSettings From(IConfiguration configuration, IHostEnvironment environment)
    {
        var section = configuration.GetSection("Gateway");
        var require = section.GetValue<bool?>("RequireHeader") ?? !environment.IsDevelopment();
        var secret = section["SharedSecret"];
        if (require && string.IsNullOrWhiteSpace(secret))
            throw new InvalidOperationException(
                "Gateway:RequireHeader is on but Gateway:SharedSecret is not set. Set the Gateway__SharedSecret environment variable, " +
                "or set Gateway:RequireHeader to false (development only).");

        return new GatewayTrustSettings { RequireHeader = require, SharedSecret = string.IsNullOrWhiteSpace(secret) ? null : secret };
    }
}

public static class GatewayTrust
{
    // Used by container health checks inside the container network, so they need no header.
    private static readonly string[] _openPaths = ["/health", "/alive"];

    /// <summary>Reads and validates the settings (throws at start-up when the switch is on and the secret is missing).</summary>
    public static TBuilder AddGatewayTrust<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        builder.Services.AddSingleton(GatewayTrustSettings.From(builder.Configuration, builder.Environment));
        return builder;
    }

    /// <summary>
    /// Rejects with 403 (empty body) every request that lacks the gateway header, except /health and /alive.
    /// Call it first in the pipeline. <paramref name="protectedPrefixes"/> limits the check to those path
    /// prefixes; null protects every path.
    /// </summary>
    public static IApplicationBuilder UseGatewayTrust(this IApplicationBuilder app, IReadOnlyCollection<string>? protectedPrefixes = null)
    {
        var settings = app.ApplicationServices.GetRequiredService<GatewayTrustSettings>();
        if (!settings.RequireHeader)
            return app;

        var logger = app.ApplicationServices.GetRequiredService<ILoggerFactory>().CreateLogger("Aero.GatewayTrust");
        var expected = SHA256.HashData(Encoding.UTF8.GetBytes(settings.SharedSecret!));
        var limiter = new WarningLimiter(TimeSpan.FromSeconds(30));

        return app.Use(async (context, next) =>
        {
            var path = context.Request.Path;
            if (IsOpen(path) || (protectedPrefixes is not null && !IsUnder(path, protectedPrefixes)))
            {
                await next(context);
                return;
            }

            if (HasValidHeader(context.Request, expected))
            {
                await next(context);
                return;
            }

            if (limiter.TryAcquire(out var suppressed))
                logger.LogWarning(
                    "Rejected {Method} {Path}: the {Header} header is missing or wrong (calls must come through the gateway). {Suppressed} similar rejections were not logged.",
                    context.Request.Method, path.ToString(), GatewayTrustSettings.HeaderName, suppressed);

            context.Response.StatusCode = StatusCodes.Status403Forbidden;
        });
    }

    internal static bool HasValidHeader(HttpRequest request, byte[] expectedHash)
    {
        var values = request.Headers[GatewayTrustSettings.HeaderName];
        if (values.Count != 1 || values[0] is not { Length: > 0 } value)
            return false;

        // Both sides are hashed first, so the comparison has the same length for every input.
        return CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(value)), expectedHash);
    }

    private static bool IsOpen(PathString path) => IsUnder(path, _openPaths);

    private static bool IsUnder(PathString path, IReadOnlyCollection<string> prefixes)
    {
        foreach (var prefix in prefixes)
            if (path.StartsWithSegments(prefix, StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    private sealed class WarningLimiter(TimeSpan interval)
    {
        private readonly Lock _gate = new();
        private long _lastTicks = long.MinValue;
        private int _suppressed;

        public bool TryAcquire(out int suppressed)
        {
            lock (_gate)
            {
                var now = Environment.TickCount64;
                if (_lastTicks != long.MinValue && now - _lastTicks < interval.TotalMilliseconds)
                {
                    _suppressed++;
                    suppressed = 0;
                    return false;
                }

                _lastTicks = now;
                suppressed = _suppressed;
                _suppressed = 0;
                return true;
            }
        }
    }
}
