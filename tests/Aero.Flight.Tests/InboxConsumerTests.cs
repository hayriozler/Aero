using Aero.Flight.Contracts.Topology;
using Aero.Flight.Domain.Messaging;
using Aero.Flight.Infrastructure.Messaging;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Contracts.Tenancy;
using DotNet.Testcontainers.Builders;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using RabbitMQ.Client;
using System.Text;

namespace Aero.Flight.Tests;

/// <summary>The inbound messages of external systems, from RabbitMQ (Docker) into the inbox of the tenant.</summary>
[Trait("Kind", "RabbitMq")]
public class InboxConsumerTests(FlightInboxPostgresFixture postgres) : IClassFixture<FlightInboxPostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class Tenants : ITenantStore
    {
        public Task<TenantInfo?> FindAsync(string tenantId, CancellationToken ct = default) =>
            Task.FromResult(tenantId == "ZMA" ? new TenantInfo("ZMA", "ZMA", "ZMA", true, []) : null);

        public Task<IReadOnlyList<TenantInfo>> GetActiveTenantsAsync(CancellationToken ct = default) => throw new NotSupportedException();
        public void Invalidate() { }
    }

    [Fact(DisplayName = "An inbound message is stored in the inbox of its tenant; one of no known tenant is not")]
    public async Task Inbound_messages_are_stored()
    {
        var cs = await postgres.CreateDatabaseAsync();
        await using var rabbit = new ContainerBuilder("rabbitmq:4.4-management")
            .WithPortBinding(5672, assignRandomHostPort: true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("Server startup complete"))
            .Build();
        await rabbit.StartAsync(Ct);
        var factory = new ConnectionFactory { HostName = rabbit.Hostname, Port = rabbit.GetMappedPublicPort(5672) };
        await using var connection = await factory.CreateConnectionAsync(Ct);

        var services = new ServiceCollection();
        services.AddSingleton<ITenantStore, Tenants>();
        services.AddScoped<ITenantContext, TenantContext>();
        services.AddSingleton(TimeProvider.System);
        services.AddScoped(_ => FlightInboxPostgresFixture.CreateContext(cs));
        await using var provider = services.BuildServiceProvider();

        using var consumer = new InboxConsumerService(provider.GetRequiredService<IServiceScopeFactory>(), connection,
            provider.GetRequiredService<ITenantStore>(), NullLogger<InboxConsumerService>.Instance);
        await consumer.StartAsync(Ct);
        await consumer.ExecuteTask!;

        await using var channel = await connection.CreateChannelAsync(cancellationToken: Ct);
        foreach (var (tenant, body) in new[] { ("XXX", "{\"n\":0}"), ("ZMA", "{\"n\":1}"), ("ZMA", "{\"n\":2}") })
        {
            var properties = new BasicProperties { Headers = new Dictionary<string, object?> { [MessageHeaders.Tenant] = tenant } };
            await channel.BasicPublishAsync(ExchangeNames.Commands, RoutingKeys.Inbound.MvtReceived,
                mandatory: false, properties, Encoding.UTF8.GetBytes(body), Ct);
        }

        var stored = new List<InboxMessage>();
        for (var i = 0; i < 100 && stored.Count < 2; i++)
        {
            await Task.Delay(100, Ct);
            await using var db = FlightInboxPostgresFixture.CreateContext(cs);
            stored = await db.InboxMessageSet.AsNoTracking().OrderBy(m => m.Id).ToListAsync(Ct);
        }

        await consumer.StopAsync(Ct);

        Assert.Equal(["{\"n\":1}", "{\"n\":2}"], stored.Select(m => m.Payload));
        Assert.All(stored, m => Assert.Equal((RoutingKeys.Inbound.MvtReceived, RoutingKeys.Inbound.MvtReceived), (m.Source, m.MessageType)));
    }
}
