using Aero.Flight.Application.Interfaces;
using Aero.Flight.Application.Messaging;
using Aero.Flight.Contracts.Topology;
using Aero.Flight.Domain.Messaging;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Contracts.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Quartz;
using System.Security.Cryptography;
using System.Text;

namespace Aero.Flight.Application.Scheduling;

[DisallowConcurrentExecution]
internal sealed class OutboxDispatchJob(
    IServiceScopeFactory scopeFactory, IMessageBus messageBus, ITenantStore tenantStore,
    TimeProvider clock, ILogger<OutboxDispatchJob> logger)
    : IJob
{
    private const int _batchSize = 20;

    public async ValueTask Execute(IJobExecutionContext context, CancellationToken cancellationToken)
    {
        var ct = cancellationToken;
        var tenantId = context.MergedJobDataMap.GetString("tenantId")!;

        await using var publisher = await messageBus.CreatePublisherAsync(ct);
        await publisher.DeclareExchangeAsync(ExchangeNames.MetadataEvents, ct);
        await publisher.DeclareExchangeAsync(ExchangeNames.Events, ct);

        await TenantQuartzRunner.RunForTenantAsync(
            scopeFactory, tenantStore, logger, "Outbox dispatch (Quartz)", tenantId,
            (sp, tenant, tct) => DispatchTenantBatchAsync(sp, publisher, tenant, tct), ct);
    }

    private async Task DispatchTenantBatchAsync(IServiceProvider sp, IMessagePublisher publisher, TenantInfo tenant, CancellationToken ct)
    {
        var db = sp.GetRequiredService<IFlightDbContext>();

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var claimedIds = await TenantQuartzRunner.ClaimPendingIdsAsync(db, PendingClaimTarget.OutboxMessage, _batchSize, ct);
        if (claimedIds.Count == 0)
        {
            await tx.CommitAsync(ct);
            return;
        }

        var pending = await db.OutboxMessageSet
            .Where(m => claimedIds.Contains(m.Id))
            .ToListAsync(ct);
        var published = 0;

        foreach (var message in pending)
        {
            try
            {
                var body = Encoding.UTF8.GetBytes(message.Payload);
                var headers = new Dictionary<string, object?> { [MessageHeaders.Tenant] = tenant.Id };
                await publisher.PublishAsync(message.Exchange, $"{tenant.Id}.{message.RoutingKey}", body, MessageIdOf(tenant.Id, message), headers, ct);
                message.MarkPublished(clock.GetUtcNow());
                published++;
            }
            catch (Exception ex)
            {
                message.MarkFailed(ex.Message);
                logger.LogWarning(ex, "Failed to publish outbox message {Id} for tenant {TenantId}.", message.Id, tenant.Id);
            }
        }

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        logger.LogInformation("Outbox dispatch published {Published}/{Claimed} messages for tenant {TenantId}.",
            published, claimedIds.Count, tenant.Id);
    }

    // The same for every publication of the outbox row, so that a consumer can tell a repeat. The time keeps it apart from the
    // row that has this number after the database was set up anew.
    internal static Guid MessageIdOf(string tenantId, OutboxMessage message) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes($"{tenantId}|{message.Id}|{message.OccurredAt.UtcTicks}")).AsSpan(0, 16));
}
