using System.Globalization;
using Aero.Scanner.Application.Inbox;
using Aero.Scanner.DataExchange.TextMessageParserSource;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Contracts.Tenancy;
using Aero.Shared.Messaging;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace Aero.Scanner.DataExchange.Monitoring;

/// <summary>When the inbox of a tenant counts as degraded. Section <c>Inbox:Health</c>.</summary>
public sealed class InboxHealthOptions
{
    public const string SectionName = "Inbox:Health";

    /// <summary>Seconds between two checks; the inbox gauges are as old as the last one.</summary>
    public int CheckSeconds { get; set; } = 60;

    /// <summary>Degraded when a pending message that nothing waiting holds back has been in the inbox longer than this.</summary>
    public TimeSpan MaxPendingAge { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>Degraded when a message has waited for its flight longer than this.</summary>
    public TimeSpan MaxFlightWaitAge { get; set; } = TimeSpan.FromHours(24);

    /// <summary>Degraded when more messages than this are waiting.</summary>
    public int MaxWaiting { get; set; } = 1000;

    /// <summary>Degraded while a message that went dead or expired within this time is still dead or expired.</summary>
    public TimeSpan RecentWindow { get; set; } = TimeSpan.FromHours(24);
}

/// <summary>
/// Looks at the inbox of every Scanner tenant and keeps the metrics up to date. Degraded, never unhealthy: the service goes on
/// working, a person has to look. The description has tenant ids, counts and ages only.
/// </summary>
internal sealed class InboxHealthCheck(
    IServiceScopeFactory scopeFactory, ITenantStore tenantStore, InboxMetrics metrics, TimeProvider clock,
    IOptions<InboxHealthOptions> options, ILogger<InboxHealthCheck> logger) : IHealthCheck
{
    public const string Name = "inbox";

    // A tenant database that does not answer must not use up the time of the check.
    private static readonly TimeSpan _tenantTimeout = TimeSpan.FromSeconds(10);

    private readonly InboxHealthOptions _options = options.Value;

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        List<TenantInfo> tenants;
        try
        {
            tenants = [.. (await tenantStore.GetActiveTenantsAsync(cancellationToken)).Where(InboxWorker.HasScanner)];
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError("Reading the tenants for the inbox health check failed: {Error}. {Stack}",
                InboxErrors.Describe(ex), InboxErrors.StackOf(ex));
            return HealthCheckResult.Degraded("The tenants could not be read.");
        }

        var results = await Task.WhenAll(tenants.Select(t => CheckTenantAsync(t, cancellationToken)));
        metrics.Keep([.. tenants.Select(t => t.Id)]);

        var problems = results.Where(r => r.Reasons.Count > 0).ToList();
        return problems.Count == 0
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Degraded(string.Join(" ", problems.Select(p => $"{p.TenantId}: {string.Join(", ", p.Reasons)}.")),
                data: problems.ToDictionary(p => p.TenantId, p => (object)p.Reasons));
    }

    private async Task<(string TenantId, IReadOnlyList<string> Reasons)> CheckTenantAsync(TenantInfo tenant, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(_tenantTimeout);
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<ITenantContext>().Set(tenant);
            var now = clock.GetUtcNow();
            var measure = await scope.ServiceProvider.GetRequiredService<InboxOperations>()
                .MeasureAsync(now - _options.RecentWindow, timeout.Token);

            var reasons = Judge(measure, now);
            metrics.Measured(tenant.Id, measure, reasons.Count > 0);
            return (tenant.Id, reasons);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogError("Tenant {TenantId}: the inbox health check failed: {Error}. {Stack}",
                tenant.Id, InboxErrors.Describe(ex), InboxErrors.StackOf(ex));
            metrics.Measured(tenant.Id, null, degraded: true);
            return (tenant.Id, ["the inbox could not be read"]);
        }
    }

    private List<string> Judge(InboxMeasure measure, DateTimeOffset now)
    {
        List<string> reasons = [];
        if (measure.OldestDuePendingAtUtc is { } pending && now - pending > _options.MaxPendingAge)
            reasons.Add($"a pending message is {Age(now - pending)} old");
        if (measure.OldestFlightWaitAtUtc is { } wait && now - wait > _options.MaxFlightWaitAge)
            reasons.Add($"a message has waited {Age(now - wait)} for its flight");
        var waiting = measure.Counts.FirstOrDefault(c => c.Status == InboxStatus.Waiting)?.Count ?? 0;
        if (waiting > _options.MaxWaiting)
            reasons.Add($"{waiting} messages are waiting");
        if (measure.RecentlyDead > 0)
            reasons.Add($"{measure.RecentlyDead} went dead in the last {Age(_options.RecentWindow)}");
        if (measure.RecentlyExpired > 0)
            reasons.Add($"{measure.RecentlyExpired} expired in the last {Age(_options.RecentWindow)}");
        return reasons;
    }

    private static string Age(TimeSpan span) => span.TotalHours >= 1
        ? string.Create(CultureInfo.InvariantCulture, $"{(long)span.TotalHours} h")
        : string.Create(CultureInfo.InvariantCulture, $"{(long)span.TotalMinutes} min");
}
