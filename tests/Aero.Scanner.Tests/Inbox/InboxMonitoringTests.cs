using Aero.Scanner.Application.Inbox;
using Aero.Scanner.Application.TextMessages.Handlers;
using Aero.Scanner.DataExchange.Monitoring;
using Aero.Scanner.DataExchange.TextMessageParserSource;
using Aero.Scanner.Domain.Aggregates.Tracking;
using Aero.Scanner.Domain.Enums;
using Aero.Shared.Contracts.Messaging;
using Aero.Shared.Messaging;
using Aero.TextMessageParser.Contracts.Responses;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using System.Diagnostics.Metrics;

namespace Aero.Scanner.Tests.TextMessageParser;

/// <summary>Health check, metrics and requeue of the inbox with the registrations of the DataExchange host.</summary>
public partial class ScannerInboxTests
{
    private static Task<HealthCheckResult> CheckAsync(Host host) =>
        ActivatorUtilities.CreateInstance<InboxHealthCheck>(host.Services).CheckHealthAsync(new HealthCheckContext(), Ct);

    private static async Task<InboxRequeue> RequeueAsync(Host host, long id, bool confirmed = true)
    {
        await using var scope = host.Services.GetRequiredService<IServiceScopeFactory>().CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<InboxOperations>().RequeueAsync([id], confirmed, Ct);
    }

    private static Task<(DepartureBaggageStatus Status, bool IsDeleted)> BagStateAsync(Host host) => host.QueryAsync(async db =>
    {
        var bag = await db.DepartureBagSet.SingleAsync(Ct);
        return (bag.DepartureBaggageStatus, bag.IsDeleted);
    });

    [Fact(DisplayName = "A requeued dead message is handled again, and an expired one is applied once its flight is there")]
    public async Task Requeued_messages_are_applied()
    {
        await using var host = await HostAsync();
        await host.DeliverAsync(Events(Bag(1)));
        host.Clock.Now = new DateTimeOffset(2026, 11, 19, 1, 0, 0, TimeSpan.Zero);
        await host.ProcessAsync();
        var expired = Assert.Single(await host.RowsAsync());
        Assert.Equal(InboxStatus.Expired, expired.Status);

        // Still no flight: past its expiry, it does not wait a second time.
        Assert.Equal([expired.Id], (await RequeueAsync(host, expired.Id)).Requeued);
        await host.ProcessAsync();
        Assert.Equal([InboxStatus.Expired], await host.StatusesAsync());

        await host.SyncAsync(Departure());
        await RequeueAsync(host, expired.Id);
        await host.ProcessAsync();
        Assert.Equal([InboxStatus.Processed], await host.StatusesAsync());
        Assert.Equal([TrackingEventType.BsmReceived], await host.HistoryAsync());
    }

    [Fact(DisplayName = "A requeued old delete removes a bag that a newer BSM announced")]
    public async Task Requeued_delete_is_applied_after_a_newer_bsm()
    {
        await using var host = await HostAsync();
        await host.SyncAsync(Departure());
        await host.DeliverAsync(Events(Bag(1)));
        await host.ProcessAsync();
        await host.DeliverAsync(Events(Bag(2, "BSMDEL", tag: "0220777777")));
        // The delete of a bag that is not there waits for it until it expires.
        host.Clock.Now = new DateTimeOffset(2026, 11, 19, 1, 0, 0, TimeSpan.Zero);
        await host.ProcessAsync();
        var delete = (await host.RowsAsync())[1];
        Assert.Equal(InboxStatus.Expired, delete.Status);
        await host.DeliverAsync(Events(Bag(3, tag: "0220777777")));
        await host.ProcessAsync();

        // The type is read from the envelope the pump stored.
        var refused = await RequeueAsync(host, delete.Id, confirmed: false);
        Assert.Equal(new InboxUnconfirmed(delete.Id, MessageTypes.DepartureBaggage, "BSMDEL", true), Assert.Single(refused.Unconfirmed));
        Assert.Empty(refused.Requeued);
        Assert.Equal(InboxStatus.Expired, (await host.RowsAsync())[1].Status);

        await RequeueAsync(host, delete.Id);
        await host.ProcessAsync();

        var newBag = await host.QueryAsync(db => db.DepartureBagSet.SingleAsync(b => b.TagNumber == "0220777777", Ct));
        Assert.True(newBag.IsDeleted);
    }

    [Fact(DisplayName = "A requeued old BSM brings back a bag that a newer delete removed")]
    public async Task Requeued_bsm_is_applied_after_a_newer_delete()
    {
        await using var host = await HostAsync();
        await host.SyncAsync(Departure());
        await host.DeliverAsync(Events(Bag(1)));
        await host.ProcessAsync();
        // The same BSM again, dead: as if its handling had failed.
        await host.DeliverAsync(Events(Bag(2)));
        var old = (await host.RowsAsync())[1];
        await MarkDeadAsync(host, old.Id);
        await host.DeliverAsync(Events(Bag(3, "BSMDEL")));
        await host.ProcessAsync();
        Assert.Equal((DepartureBaggageStatus.Deleted, true), await BagStateAsync(host));

        await RequeueAsync(host, old.Id);
        await host.ProcessAsync();

        Assert.Equal((DepartureBaggageStatus.Waiting, false), await BagStateAsync(host));
    }

    private static Task<int> MarkDeadAsync(Host host, long id) => host.QueryAsync(db => db.InboxMessageSet.Where(m => m.Id == id)
        .ExecuteUpdateAsync(s => s.SetProperty(m => m.Status, InboxStatus.Dead).SetProperty(m => m.ProcessedAtUtc, host.Clock.Now), Ct));

    [Fact(DisplayName = "A requeued old flight update overwrites what a newer one set")]
    public async Task Requeued_flight_update_overwrites_newer_data()
    {
        await using var host = await HostAsync();
        await AcceptFlightAsync(host, FlightJson(estimatedHour: 10));
        var old = Assert.Single(await host.RowsAsync()).Id;
        await MarkDeadAsync(host, old);
        await AcceptFlightAsync(host, FlightJson(estimatedHour: 11));
        await host.ProcessAsync();

        var refused = await RequeueAsync(host, old, confirmed: false);
        Assert.Equal(new InboxUnconfirmed(old, MessageTypes.FlightUpdated, null, true), Assert.Single(refused.Unconfirmed));
        await host.ProcessAsync();
        Assert.Equal([At(11)], await EstimatesAsync(host));

        await RequeueAsync(host, old);
        await host.ProcessAsync();
        Assert.Equal([At(10)], await EstimatesAsync(host));
    }

    [Fact(DisplayName = "A requeued flight update wakes the bag message that waits for its flight")]
    public async Task Requeued_flight_update_wakes_waiting_bag_messages()
    {
        await using var host = await HostAsync();
        await AcceptFlightAsync(host, FlightJson());
        var update = Assert.Single(await host.RowsAsync()).Id;
        await MarkDeadAsync(host, update);
        await host.DeliverAsync(Events(Bag(1)));
        await host.ProcessAsync();
        Assert.Equal([InboxStatus.Dead, InboxStatus.Waiting], await host.StatusesAsync());

        await RequeueAsync(host, update);
        await host.ProcessAsync();

        Assert.Equal([InboxStatus.Processed, InboxStatus.Processed], await host.StatusesAsync());
        Assert.Equal([TrackingEventType.BsmReceived], await host.HistoryAsync());
    }

    [Fact(DisplayName = "The bag types that need no confirmation are those the BRS has no handler for")]
    public async Task Types_without_effect_match_the_handlers()
    {
        await using var db = ScannerPostgresFixture.CreateContext(await postgres.CreateMigratedDatabaseAsync());
        var handlers = new ParserHandlers(new BrsOperations(db, ScannerPostgresFixture.Recorder(db), NullLogger.Instance));
        var all = handlers.Bag.Values.Select(h => (h.MessageType, Unsupported: h is UnsupportedEventHandler<ParsedMessageResponse>))
            .Concat(handlers.ArrivalBag.Values.Select(h => (h.MessageType, Unsupported: h is UnsupportedEventHandler<ArrivalBaggageEventResponse>)))
            .ToList();

        Assert.Equal(ParserHandlers.BagTypesWithoutEffect.Order(), all.Where(h => h.Unsupported).Select(h => h.MessageType).Distinct().Order());
        Assert.Equal(["BSM", "BSMCHG", "BSMDEL", "BUM"], all.Where(h => !h.Unsupported).Select(h => h.MessageType).Distinct().Order());
    }

    [Fact(DisplayName = "The health check is degraded for old pending, long flight waits and recently dead or expired messages")]
    public async Task Health()
    {
        await using var host = await HostAsync();
        Assert.Equal(HealthStatus.Healthy, (await CheckAsync(host)).Status);

        // TK400 is missing: the first waits and holds back the second, which therefore is not an old pending one.
        await host.DeliverAsync(Events(Bag(1), Bag(2, "BPM")));
        await host.ProcessAsync();
        Assert.Equal([InboxStatus.Waiting, InboxStatus.Pending], await host.StatusesAsync());
        host.Clock.Now = host.Clock.Now.AddHours(23);
        Assert.Equal(HealthStatus.Healthy, (await CheckAsync(host)).Status);

        host.Clock.Now = host.Clock.Now.AddHours(2);
        var waiting = await CheckAsync(host);
        Assert.Equal(HealthStatus.Degraded, waiting.Status);
        Assert.Equal("AYT: a message has waited 25 h for its flight.", waiting.Description);

        // Nobody works on the inbox: a message of another flight stays pending.
        await host.DeliverAsync(Events(Bag(3, number: "500")));
        host.Clock.Now = host.Clock.Now.AddMinutes(6);
        Assert.Contains("a pending message is 6 min old", (await CheckAsync(host)).Description);

        // Past the flight date + 7 days both waits expire.
        await host.ProcessAsync();
        host.Clock.Now = new DateTimeOffset(2026, 11, 19, 1, 0, 0, TimeSpan.Zero);
        await host.ProcessAsync();
        var expired = await CheckAsync(host);
        Assert.Equal("AYT: 2 expired in the last 24 h.", expired.Description);
        Assert.DoesNotContain("DOE", expired.Description);

        host.Clock.Now = host.Clock.Now.AddHours(25);
        Assert.Equal(HealthStatus.Healthy, (await CheckAsync(host)).Status);

        await host.AcceptAsync(ParserEnvelopes.For(_tenant, Bag(9)) with { Version = 99 });
        await host.ProcessAsync();
        Assert.Equal("AYT: 1 went dead in the last 24 h.", (await CheckAsync(host)).Description);
    }

    [Fact(DisplayName = "Too many waiting messages and an inbox that cannot be read degrade the health check")]
    public async Task Health_of_a_full_or_unreadable_inbox()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await using var host = new Host(cs, configure: s => s.Configure<InboxHealthOptions>(o => o.MaxWaiting = 1));
        await host.DeliverAsync(Events(Bag(1), Bag(2, number: "500")));
        await host.ProcessAsync();
        Assert.Equal("AYT: 2 messages are waiting.", (await CheckAsync(host)).Description);

        await using var broken = new Host(new NpgsqlConnectionStringBuilder(cs) { Database = "missing" }.ConnectionString);
        var result = await CheckAsync(broken);
        Assert.Equal((HealthStatus.Degraded, "AYT: the inbox could not be read."), (result.Status, result.Description));
    }

    [Fact(DisplayName = "The host runs the health check by itself and publishes counts, ages and results as metrics")]
    public async Task Metrics_and_registration()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await using var host = new Host(cs, configure: s => s.AddInboxMonitoring(new ConfigurationBuilder().Build()));
        var metrics = host.Services.GetRequiredService<InboxMetrics>();
        var seen = new Dictionary<string, double>();
        using var listener = new MeterListener
        {
            InstrumentPublished = (instrument, l) =>
            {
                if (ReferenceEquals(instrument.Meter, metrics.Meter))
                    l.EnableMeasurementEvents(instrument);
            }
        };
        void Record<T>(Instrument instrument, T value, ReadOnlySpan<KeyValuePair<string, object?>> tags, object? state)
            where T : struct => seen[$"{instrument.Name} {string.Join(' ', tags.ToArray().Select(t => t.Value))}"] = Convert.ToDouble(value);
        listener.SetMeasurementEventCallback<long>(Record);
        listener.SetMeasurementEventCallback<int>(Record);
        listener.SetMeasurementEventCallback<double>(Record);
        listener.Start();

        await host.SyncAsync(Departure());
        await host.DeliverAsync(Events(Bag(1), Bag(2, number: "500")));
        using var worker = host.Worker();
        await worker.StartAsync(Ct);
        for (var i = 0; i < 300 && (await host.StatusesAsync()).Contains(InboxStatus.Pending); i++)
            await Task.Delay(100, Ct);
        await worker.StopAsync(Ct);
        host.Clock.Now = host.Clock.Now.AddMinutes(10);

        var report = await host.Services.GetRequiredService<HealthCheckService>().CheckHealthAsync(Ct);
        listener.RecordObservableInstruments();

        Assert.Equal(HealthStatus.Healthy, report.Entries["inbox"].Status);
        Assert.Single(host.Services.GetServices<IHealthCheckPublisher>());
        Assert.Equal(1, seen["aero.inbox.handled AYT processed"]);
        Assert.Equal(1, seen["aero.inbox.handled AYT waiting"]);
        Assert.Equal(1, seen["aero.inbox.messages AYT Waiting"]);
        Assert.Equal(0, seen["aero.inbox.messages AYT Dead"]);
        Assert.Equal(600, seen["aero.inbox.oldest.age AYT Waiting"]);
        Assert.Equal(0, seen["aero.inbox.oldest.age AYT Pending"]);
        Assert.Equal(0, seen["aero.inbox.degraded AYT"]);
    }
}
