using Aero.Shared.Application.Tenancy;
using Aero.Shared.Domain;
using Aero.Shared.Messaging;
using Aero.Shared.Messaging.Infrastructure.RabbitMq;
using RabbitMQ.Client;

namespace Aero.Scanner.DataExchange.AeroFlightSource;

// Receives the RabbitMQ flight updates of Aero Flight into the BRS inbox of the tenant, where FlightInboxHandler applies them.
// An update is acknowledged once it is stored. It connects only once a tenant uses Aero Flight.
internal sealed class AeroFlightUpdatesConsumer(
    IServiceProvider services, AeroFlightTenantScopes scopes, TimeProvider clock, ILogger<AeroFlightUpdatesConsumer> logger)
    : RabbitMqConsumer(new QueueBinding(AeroFlightSourceOptions.Queue, AeroFlightSourceOptions.Exchange, "#"), logger)
{
    protected override async Task<IConnection?> ConnectAsync(CancellationToken ct)
    {
        while ((await scopes.EnabledTenantIdsAsync(ct)).Count == 0)
            await Task.Delay(TimeSpan.FromMinutes(1), ct);

        var connection = services.GetService<IConnection>();
        if (connection is null)
            logger.LogWarning("A tenant uses Aero Flight but no 'rabbitmq' connection is configured, so flight updates are not received; the flights are only loaded at startup.");
        return connection;
    }

    protected override async Task<bool> HandleAsync(ConsumedMessage message, CancellationToken ct)
    {
        // A tenant that does not use Aero Flight gets nothing from this queue.
        if (await scopes.CreateAsync(message.TenantId, ct) is not { } scope)
            return true;

        await using (scope)
        {
            // Without a BRS database there is nowhere to keep it.
            var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>();
            if (await tenant.GetSettingValueAsync(TenantInterfaceSettingConst.ScannerConnectionStringKey, ct) is null)
            {
                logger.LogWarning("Tenant {TenantId} uses Aero Flight but has no BRS database; the flight update is dropped.", message.TenantId);
                return true;
            }

            var inbox = scope.ServiceProvider.GetRequiredService<IInboxStore>();
            await inbox.AcceptAsync(FlightEnvelopes.Source,
                FlightEnvelopes.For(message.MessageId, message.TenantId, message.RoutingKey, message.Body, clock.GetUtcNow()), ct);
        }

        return true;
    }
}
