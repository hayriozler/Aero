using Aero.Shared.Application.Tenancy;
using Aero.Shared.Contracts.Tenancy;
using Aero.Shared.Domain;
using Microsoft.Extensions.Options;

namespace Aero.TextMessageParser.Application.Services;

/// <summary>
/// Runs <see cref="TextMessagePurge"/> once a day for every active tenant with a text parser database, the first time shortly
/// after the start. A tenant that fails does not stop the others; the run is then repeated after an hour.
/// </summary>
public sealed class MessageRetentionService(
    ILogger<MessageRetentionService> logger,
    IServiceScopeFactory serviceFactory,
    ITenantStore tenantStore,
    IOptions<MessageRetentionOptions> options) : BackgroundService
{
    private static readonly TimeSpan _startDelay = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan _interval = TimeSpan.FromDays(1);
    private static readonly TimeSpan _retryAfter = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(_startDelay, stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            var succeeded = await PurgeTenantsAsync(stoppingToken);
            await Task.Delay(succeeded ? _interval : _retryAfter, stoppingToken);
        }
    }

    /// <summary>One run over all tenants. False when the tenants could not be read or a tenant failed.</summary>
    public async Task<bool> PurgeTenantsAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<TenantInfo> tenants;
        try
        {
            tenants = await tenantStore.GetActiveTenantsAsync(cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(ex, "Could not read the active tenants to purge old messages");
            return false;
        }

        var succeeded = true;
        foreach (var tenant in tenants.Where(HasParserDatabase))
        {
            using var tenantScope = logger.BeginTenantScope(tenant.Id);
            try
            {
                await using var scope = serviceFactory.CreateAsyncScope();
                scope.ServiceProvider.GetRequiredService<ITenantContext>().Set(tenant);
                var result = await scope.ServiceProvider.GetRequiredService<TextMessagePurge>().PurgeAsync(DateTime.UtcNow, cancellationToken);

                if (result.Deleted > 0)
                    logger.LogInformation("Tenant {TenantId}: deleted {Count} text message(s) older than {Days} days", tenant.Id, result.Deleted, options.Value.Days);
                if (result.HeldForUnpublishedEvents > 0)
                    logger.LogWarning("Tenant {TenantId}: {Count} text message(s) older than {Days} days are kept because their events are not published",
                        tenant.Id, result.HeldForUnpublishedEvents, options.Value.Days);
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                succeeded = false;
                logger.LogError(ex, "Tenant {TenantId}: purging old messages failed", tenant.Id);
            }
        }
        return succeeded;
    }

    private static bool HasParserDatabase(TenantInfo tenant) =>
        tenant.TenantInterfaces.Any(i => i.Settings.Any(s =>
            string.Equals(s.Key, TenantInterfaceSettingConst.TextParserConnectionStringKey, StringComparison.OrdinalIgnoreCase)));
}
