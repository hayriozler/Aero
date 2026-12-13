using System.Text;
using Aero.Scanner.Application.Flights;
using Aero.Scanner.DataExchange.AeroFlightSource;
using Aero.Scanner.Domain.Aggregates.Tracking;
using Aero.Shared.Contracts.Messaging;
using Aero.Shared.Messaging;
using Aero.Shared.Messaging.Infrastructure.RabbitMq;
using DotNet.Testcontainers.Builders;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using RabbitMQ.Client;

namespace Aero.Scanner.Tests.TextMessageParser;

/// <summary>The flight updates of Aero Flight through the BRS inbox.</summary>
public partial class ScannerInboxTests
{
    // Aero Flight publishes "{tenant}.{routing key}" (OutboxDispatchJob).
    private const string _updatedKey = _tenant + ".flight.departure.updated";

    /// <summary>The flight sync of the application, which can fail after it has saved.</summary>
    private sealed class FailingSync(FlightSyncService inner, Faults faults) : IFlightSyncService
    {
        public async Task ApplyAsync(IReadOnlyList<SyncedFlight> flights, CancellationToken ct)
        {
            await inner.ApplyAsync(flights, ct);
            if (faults.Calls-- > 0)
                throw new InvalidOperationException("sync failed");
        }

        public Task<bool> RemoveAsync(string direction, string remoteId, CancellationToken ct) => inner.RemoveAsync(direction, remoteId, ct);
    }

    // Departure TK400 as Aero Flight publishes it; the hours are those of 12 November.
    private static byte[] FlightJson(int estimatedHour = 9, string number = "400", string day = "12") => Encoding.UTF8.GetBytes($$"""
        {"flightType":"Departure","flight":{"id":7,"airlineCode":"TK","flightNumber":"{{number}}",
         "std":"2026-11-{{day}}T09:00:00+00:00","etd":"2026-11-{{day}}T{{estimatedHour:00}}:00:00+00:00","destinationAirportCode":"JFK"} }
        """);

    private static Task<bool> AcceptFlightAsync(Host host, byte[] body, string routingKey = _updatedKey) =>
        host.AcceptAsync(FlightEnvelopes.Source, FlightEnvelopes.For(Guid.NewGuid(), _tenant, routingKey, body, host.Clock.Now));

    private static Task<List<DateTime?>> EstimatesAsync(Host host) =>
        host.QueryAsync(db => db.DepartureFlightSet.Select(f => f.EstimatedDateTime).ToListAsync(Ct));

    private static DateTime At(int hour) => new(2026, 11, 12, hour, 0, 0, DateTimeKind.Utc);

    [Fact(DisplayName = "A flight update that fails is kept, leaves nothing behind and is applied when it is retried")]
    public async Task Failing_flight_update_is_retried()
    {
        await using var host = await HostAsync();
        await AcceptFlightAsync(host, FlightJson());
        host.SyncFaults.Calls = 1;

        Assert.Equal(InboxStep.Failed, await host.StepAsync());

        var row = Assert.Single(await host.RowsAsync());
        Assert.Equal((InboxStatus.Pending, 1, "aodb", "flightsync"), (row.Status, row.Attempts, row.Source, row.OrderingKey));
        Assert.Equal("InvalidOperationException", row.LastError);
        Assert.Empty(await EstimatesAsync(host));

        Assert.Equal(InboxStep.Processed, await host.StepAsync());
        Assert.Equal([At(9)], await EstimatesAsync(host));
    }

    [Fact(DisplayName = "A later flight update does not overtake one that waits for its retry")]
    public async Task Flight_updates_keep_their_order()
    {
        await using var host = new Host(await postgres.CreateMigratedDatabaseAsync(),
            configure: s => s.Configure<InboxOptions>(o => o.RetryDelay = TimeSpan.FromMinutes(1)));
        await AcceptFlightAsync(host, FlightJson(estimatedHour: 10));
        await AcceptFlightAsync(host, FlightJson(estimatedHour: 11));
        host.SyncFaults.Calls = 1;

        Assert.Equal(InboxStep.Failed, await host.StepAsync());
        Assert.Equal(InboxStep.Idle, await host.StepAsync());

        host.Clock.Now = host.Clock.Now.AddMinutes(2);
        await host.ProcessAsync();

        Assert.All(await host.StatusesAsync(), s => Assert.Equal(InboxStatus.Processed, s));
        Assert.Equal([At(11)], await EstimatesAsync(host));
    }

    [Fact(DisplayName = "A new flight from an update wakes the baggage messages that wait for it, and they are applied")]
    public async Task Flight_update_wakes_waiting_bag_messages()
    {
        await using var host = await HostAsync();
        await host.DeliverAsync(Events(Bag(1)));
        await host.ProcessAsync();
        Assert.Equal([InboxStatus.Waiting], await host.StatusesAsync());

        await AcceptFlightAsync(host, FlightJson());
        await host.ProcessAsync();

        Assert.All(await host.StatusesAsync(), s => Assert.Equal(InboxStatus.Processed, s));
        Assert.Equal([TrackingEventType.BsmReceived], await host.HistoryAsync());
    }

    [Theory(DisplayName = "A delete from the flight system removes the flight")]
    [InlineData(_tenant + ".flight.departure.deleted")]
    // A publisher that does not put the tenant in front.
    [InlineData("flight.departure.deleted")]
    public async Task Flight_delete(string deletedKey)
    {
        await using var host = await HostAsync();
        await AcceptFlightAsync(host, FlightJson());
        await AcceptFlightAsync(host, FlightJson(), deletedKey);
        await host.ProcessAsync();

        Assert.Equal([MessageTypes.FlightUpdated, MessageTypes.FlightDeleted], (await host.RowsAsync()).Select(r => r.Type));
        Assert.All(await host.StatusesAsync(), s => Assert.Equal(InboxStatus.Processed, s));
        Assert.Empty(await EstimatesAsync(host));
    }

    [Fact(DisplayName = "The window of the flights is measured from the receipt, and what is not JSON is kept dead without holding back")]
    public async Task Flight_window_and_unreadable_update()
    {
        await using var host = await HostAsync();
        await AcceptFlightAsync(host, Encoding.UTF8.GetBytes("not json"));
        await AcceptFlightAsync(host, FlightJson(number: "900", day: "20"));
        await AcceptFlightAsync(host, FlightJson());
        // Handled long after it was received, as after an outage.
        host.Clock.Now = host.Clock.Now.AddDays(10);
        await host.ProcessAsync();

        Assert.Equal([InboxStatus.Dead, InboxStatus.Skipped, InboxStatus.Processed], await host.StatusesAsync());
        Assert.Equal([At(9)], await EstimatesAsync(host));
    }

    [Fact(DisplayName = "The consumer acknowledges a flight update once it is stored; one it cannot store comes back first")]
    public async Task Consumer_stores_before_it_acknowledges()
    {
        await using var rabbit = new ContainerBuilder("rabbitmq:4.4-management")
            .WithPortBinding(5672, assignRandomHostPort: true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("Server startup complete"))
            .Build();
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await rabbit.StartAsync(Ct);
        var factory = new ConnectionFactory { HostName = rabbit.Hostname, Port = rabbit.GetMappedPublicPort(5672) };
        await using var connection = await factory.CreateConnectionAsync(Ct);
        await using var host = new Host(cs, configure: s => s.AddSingleton(connection));
        await using var channel = await connection.CreateChannelAsync(cancellationToken: Ct);
        await channel.ExchangeDeclareAsync(AeroFlightSourceOptions.Exchange, ExchangeType.Topic, durable: true, cancellationToken: Ct);
        await channel.QueueDeclareAsync(AeroFlightSourceOptions.Queue, durable: true, exclusive: false, autoDelete: false, cancellationToken: Ct);
        await channel.QueueBindAsync(AeroFlightSourceOptions.Queue, AeroFlightSourceOptions.Exchange, routingKey: "#", cancellationToken: Ct);
        // The last is the second publication again, as the broker or the outbox of Aero Flight can repeat it: it is stored once.
        var ids = new Dictionary<int, string> { [10] = Guid.NewGuid().ToString(), [11] = Guid.NewGuid().ToString(), [12] = Guid.NewGuid().ToString() };
        foreach (var hour in new[] { 10, 11, 12, 11 })
        {
            var properties = new BasicProperties { MessageId = ids[hour], Headers = new Dictionary<string, object?> { [RabbitMqConsumer.TenantHeader] = _tenant } };
            await channel.BasicPublishAsync(AeroFlightSourceOptions.Exchange, _updatedKey, mandatory: false, properties, FlightJson(hour), Ct);
        }

        var scopes = new AeroFlightTenantScopes(host.Services.GetRequiredService<IServiceScopeFactory>(), host.Tenants);
        using var consumer = new AeroFlightUpdatesConsumer(host.Services, scopes, host.Clock, NullLogger<AeroFlightUpdatesConsumer>.Instance);
        // The first delivery fails to find its tenant; the start of the consumer only lists the tenants.
        host.Tenants.FailingFinds = 1;
        await consumer.StartAsync(Ct);
        for (var i = 0; i < 300 && (await host.RowsAsync()).Count < 3; i++)
            await Task.Delay(100, Ct);
        await Task.Delay(1000, Ct); // the repeat
        await consumer.StopAsync(Ct);

        var rows = await host.RowsAsync();
        Assert.Equal(["T10:00", "T11:00", "T12:00"],
            rows.Select(r => r.Payload[(r.Payload.IndexOf("\"etd\"", StringComparison.Ordinal) + 1)..]).Select(p => p[p.IndexOf('T')..(p.IndexOf('T') + 6)]));
        Assert.True(host.Tenants.FailingFinds < 0);
        await host.ProcessAsync();
        Assert.Equal([At(12)], await EstimatesAsync(host));
        Assert.Equal(0u, await channel.MessageCountAsync(AeroFlightSourceOptions.Queue, Ct));
    }
}
