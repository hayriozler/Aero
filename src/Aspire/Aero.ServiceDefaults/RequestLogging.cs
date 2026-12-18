using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Diagnostics;

namespace Aero.ServiceDefaults;

public static class RequestLoggingExtensions
{
    private static readonly string[] _quietPrefixes = ["/health", "/alive", "/_framework", "/_content", "/_blazor", "/favicon"];

    /// <summary>
    /// One log line per request: method, path, status and duration. Never the query string, headers, cookies or body, which
    /// can carry tokens and passwords. Health checks and Blazor framework files are left out. Put it first in the pipeline.
    /// </summary>
    public static IApplicationBuilder UseAeroRequestLogging(this IApplicationBuilder app)
    {
        var logger = app.ApplicationServices.GetRequiredService<ILoggerFactory>().CreateLogger("Aero.Http.Requests");

        return app.Use(async (context, next) =>
        {
            if (IsQuiet(context.Request.Path))
            {
                await next(context);
                return;
            }

            var start = Stopwatch.GetTimestamp();
            try
            {
                await next(context);
            }
            catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                // The exception itself is logged where it is handled (or by the server); this line only records the outcome.
                Write(logger, context, StatusCodes.Status500InternalServerError, start);
                throw;
            }

            Write(logger, context, context.Response.StatusCode, start);
        });
    }

    private static bool IsQuiet(PathString path)
    {
        foreach (var prefix in _quietPrefixes)
        {
            if (path.StartsWithSegments(prefix, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private static void Write(ILogger logger, HttpContext context, int status, long start)
    {
        var level = status >= 500 ? LogLevel.Warning : LogLevel.Information;
        if (!logger.IsEnabled(level))
            return;

        // The tenant is known once routing ran (Flight API: /{tenantId}/...) or from the signed-in user (web hosts).
        var tenant = context.GetRouteValue("tenantId") as string ?? context.User.FindFirst("tenant")?.Value;
        var elapsedMs = (long)Stopwatch.GetElapsedTime(start).TotalMilliseconds;

        using var scope = tenant is null ? null : logger.BeginScope("Tenant {TenantId}", tenant);
        logger.Log(level, "HTTP {Method} {Path} responded {StatusCode} in {ElapsedMs} ms",
            context.Request.Method, context.Request.Path.Value, status, elapsedMs);
    }
}

public static class LifetimeLoggingExtensions
{
    /// <summary>
    /// Logs the start and the stop of the service, and the exceptions nothing caught (which end the process).
    /// </summary>
    public static WebApplication LogAeroLifetime(this WebApplication app)
    {
        var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Aero.Lifetime");
        var lifetime = app.Lifetime;
        var name = app.Environment.ApplicationName;

        lifetime.ApplicationStarted.Register(() => logger.LogInformation(
            "{Application} started in {Environment}, listening on {Urls}",
            name, app.Environment.EnvironmentName, string.Join(", ", app.Urls)));
        lifetime.ApplicationStopping.Register(() => logger.LogInformation("{Application} is stopping", name));
        lifetime.ApplicationStopped.Register(() => logger.LogInformation("{Application} stopped", name));

        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            logger.LogCritical(e.ExceptionObject as Exception, "Unhandled exception, the process is terminating: {IsTerminating}", e.IsTerminating);
        TaskScheduler.UnobservedTaskException += (_, e) =>
            logger.LogError(e.Exception, "A task failed and nobody observed it");

        return app;
    }
}
