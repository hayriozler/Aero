using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace Aero.Scanner.DataExchange.Monitoring;

public static class InboxMonitoring
{
    /// <summary>The counters of the inbox worker; the worker needs them.</summary>
    public static IServiceCollection AddInboxMetrics(this IServiceCollection services)
    {
        services.AddMetrics();
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<InboxMetrics>();
        return services;
    }

    /// <summary>
    /// The inbox health check, run every <see cref="InboxHealthOptions.CheckSeconds"/>. This host has no HTTP endpoint, so it
    /// is a publisher that makes the check run: a degraded result is logged as a warning and shows in <c>aero.inbox.degraded</c>.
    /// </summary>
    public static IServiceCollection AddInboxMonitoring(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddInboxMetrics();
        services.AddOptions<InboxHealthOptions>().Bind(configuration.GetSection(InboxHealthOptions.SectionName));
        services.AddHealthChecks().AddCheck<InboxHealthCheck>(InboxHealthCheck.Name);
        services.AddOptions<HealthCheckPublisherOptions>().Configure<IOptions<InboxHealthOptions>>((publisher, health) =>
            publisher.Period = TimeSpan.FromSeconds(Math.Max(5, health.Value.CheckSeconds)));
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IHealthCheckPublisher, HealthLogPublisher>());
        return services;
    }
}

// The health check service itself logs every degraded result as a warning; this adds when it is over.
internal sealed class HealthLogPublisher(ILogger<HealthLogPublisher> logger) : IHealthCheckPublisher
{
    private HealthStatus _last = HealthStatus.Healthy;

    public Task PublishAsync(HealthReport report, CancellationToken cancellationToken)
    {
        if (report.Status == HealthStatus.Healthy && _last != HealthStatus.Healthy)
            logger.LogInformation("Health is back to {Status}.", report.Status);
        _last = report.Status;
        return Task.CompletedTask;
    }
}
