using Aero.Flight.Contracts.Topology;
using Aero.Flight.Domain.Messaging;
using Aero.Flight.Infrastructure.Persistence;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Messaging.Infrastructure.RabbitMq;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using System.Text;

namespace Aero.Flight.Infrastructure.Messaging;

internal sealed class InboxConsumerService(
    IServiceScopeFactory scopeFactory, IConnection connection, ITenantStore tenantStore,
    ILogger<InboxConsumerService> logger)
    : RabbitMqConsumer(new QueueBinding(QueueNames.AeroFlightInboundMessages, ExchangeNames.Inbound, "#"), logger)
{
    protected override Task<IConnection?> ConnectAsync(CancellationToken ct) => Task.FromResult<IConnection?>(connection);

    protected override async Task<bool> HandleAsync(ConsumedMessage message, CancellationToken ct)
    {
        var tenant = await tenantStore.FindAsync(message.TenantId, ct);
        if (tenant is null || !tenant.IsActive)
        {
            logger.LogWarning("Dead-lettering an inbound message for unknown tenant {TenantId}.", message.TenantId);
            return false;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().Set(tenant);
        var db = scope.ServiceProvider.GetRequiredService<AeroFlightDbContext>();
        var clock = scope.ServiceProvider.GetRequiredService<TimeProvider>();

        var payload = Encoding.UTF8.GetString(message.Body.Span);
        db.Add(InboxMessage.Create(message.RoutingKey, message.RoutingKey, payload, clock.GetUtcNow()));
        await db.SaveChangesAsync(ct);
        return true;
    }
}
