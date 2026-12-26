using Aero.Fids.Application;
using Aero.Fids.Application.Flights;
using Aero.Fids.Application.ReferenceData;
using Aero.Fids.Domain.ReferenceData;
using Aero.Fids.Web.BackgroundServices;
using Aero.Fids.Web.Boards;
using Aero.Flight.Contracts.Outbound;
using Aero.Flight.Contracts.Topology;
using DotNet.Testcontainers.Builders;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using RabbitMQ.Client;
using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;

namespace Aero.Fids.Tests;

/// <summary>The metadata changes of Aero Flight through a real RabbitMQ (Docker), where the bindings decide what arrives.</summary>
[Trait("Kind", "RabbitMq")]
public class MetadataUpdatesConsumerTests
{
    private const string _tenant = FakeFidsTenantStore.TenantId;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact(DisplayName = "A change of every reference entity reaches FIDS under the key Aero Flight publishes")]
    public async Task Changes_arrive()
    {
        await using var rabbit = new ContainerBuilder("rabbitmq:4.4-management")
            .WithPortBinding(5672, assignRandomHostPort: true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("Server startup complete"))
            .Build();
        await rabbit.StartAsync(Ct);
        var factory = new ConnectionFactory { HostName = rabbit.Hostname, Port = rabbit.GetMappedPublicPort(5672) };
        await using var connection = await factory.CreateConnectionAsync(Ct);
        await using var services = new ServiceCollection().AddLogging().AddSignalR().Services.BuildServiceProvider();
        var hub = services.GetRequiredService<IHubContext<BoardHub>>();
        var names = new Recorded();
        var store = new FlightBoardStore(new FakeClock(DateTimeOffset.UtcNow), new TenantTimeZones());
        using var consumer = new MetadataUpdatesConsumer(connection, names,
            new BoardPublisher(hub, store, null!, names, NullLogger<BoardPublisher>.Instance), NullLogger<MetadataUpdatesConsumer>.Instance);
        await consumer.StartAsync(Ct);
        await consumer.ExecuteTask!;

        await using var channel = await connection.CreateChannelAsync(cancellationToken: Ct);
        foreach (var entity in ReferenceEntities.All)
        {
            // As MetadataOutboxInterceptor writes it and OutboxDispatchJob publishes it: "{tenant}.{entity}.{operation}".
            var change = new MetadataDataChanged(entity, RoutingKeys.MetadataData.Updated, "X1", null, DateTimeOffset.UtcNow);
            var properties = new BasicProperties { Headers = new Dictionary<string, object?> { [MessageHeaders.Tenant] = _tenant } };
            await channel.BasicPublishAsync(ExchangeNames.MetadataEvents,
                $"{_tenant}.{RoutingKeys.MetadataData.For(entity, RoutingKeys.MetadataData.Updated)}",
                mandatory: false, properties, Encoding.UTF8.GetBytes(JsonSerializer.Serialize(change)), Ct);
        }

        for (var i = 0; i < 100 && names.Entities.Count < ReferenceEntities.All.Count; i++)
            await Task.Delay(100, Ct);
        await consumer.StopAsync(Ct);

        Assert.Equal(ReferenceEntities.All, names.Entities);
    }

    private sealed class Recorded : IReferenceDataStore
    {
        public ConcurrentQueue<string> Entities { get; } = new();

        public bool Apply(string tenantId, string entity, string operation, string code, JsonElement? data)
        {
            Entities.Enqueue(entity);
            return false;
        }

        public Task<bool> EnsureLoadedAsync(string tenantId, CancellationToken ct) => Task.FromResult(true);
        public Task<ReferenceLoadResult> ReloadAsync(string tenantId, CancellationToken ct) => Task.FromResult(new ReferenceLoadResult(true, null));
        public bool IsLoaded(string tenantId) => true;
        public IReadOnlyCollection<string> LoadedTenants => [];
        public TenantReferenceData Get(string tenantId) => TenantReferenceData.Empty;
    }
}
