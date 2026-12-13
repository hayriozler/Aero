using System.Text.Json;
using Aero.Scanner.Application;
using Aero.Scanner.Application.Flights;
using Aero.Scanner.DataExchange.AeroFlightSource;
using Aero.Scanner.DataExchange.TextMessageParserSource;
using Aero.Scanner.Domain.Aggregates.Mappings;
using Aero.Scanner.Domain.Aggregates.Tracking;
using Aero.Scanner.Domain.Enums;
using Aero.Scanner.Infrastructure;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Contracts.Messaging;
using Aero.Shared.Contracts.Tenancy;
using Aero.Shared.Domain;
using Aero.Shared.Infrastructure.Diagnostics;
using Aero.Shared.Messaging;
using Aero.TextMessageParser.Contracts.Responses;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using FakeClient = Aero.Scanner.Tests.TextMessageParser.ParserFeedPumpTests.FakeClient;

namespace Aero.Scanner.Tests.TextMessageParser;

// Alone: these save through the audit interceptor, which reads a static list of audit types that other classes are still filling
// while they build their EF models. A host builds its one model before its first save.
[CollectionDefinition(nameof(ScannerInboxTests), DisableParallelization = true)]
public class ScannerInboxCollection;

/// <summary>
/// The pull feed through the BRS inbox against the real Scanner schema (PostgreSQL, Docker), with the registrations of the
/// DataExchange host.
/// </summary>
[Trait("Kind", "Postgres")]
[Collection(nameof(ScannerInboxTests))]
public partial class ScannerInboxTests(ScannerPostgresFixture postgres) : IClassFixture<ScannerPostgresFixture>
{
    private const string _tenant = "AYT";
    private const string _tag = "0220123456";
    private static readonly DateOnly _day = new(2026, 11, 12);
    private static readonly DateTime _received = new(2026, 11, 12, 6, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 11, 12, 6, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Tenant(string connectionString) : ITenantContext
    {
        public string TenantId => _tenant;
        public bool IsResolved => true;
        public string? GetSettingValue(string key) => key == TenantInterfaceSettingConst.ScannerConnectionStringKey ? connectionString : null;
        public Task<string?> GetSettingValueAsync(string key, CancellationToken cancellationToken = default) => Task.FromResult(GetSettingValue(key));
        public void Set(TenantInfo tenant) { }
    }

    private sealed class Tenants : ITenantStore
    {
        private static readonly TenantInfo _info = new(_tenant, _tenant, "LTAI", true,
            [new TenantInterfaceInfo(TenantInterfaceSettingConst.ScannerInterfaceCodeKey, []),
                new TenantInterfaceInfo(TenantInterfaceSettingConst.FlightInterfaceCodeKey, [])]);
        /// <summary>How many of the next lookups of the tenant fail, as when the tenant catalog cannot be reached.</summary>
        public int FailingFinds { get; set; }

        public Task<TenantInfo?> FindAsync(string tenantId, CancellationToken ct = default) =>
            FailingFinds-- > 0 ? throw new InvalidOperationException("catalog down") : Task.FromResult<TenantInfo?>(_info);
        public Task<IReadOnlyList<TenantInfo>> GetActiveTenantsAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<TenantInfo>>([_info]);
        public void Invalidate() { }
    }

    /// <summary>The handler of the host, which fails once with a real transient database error after it has done its work.</summary>
    private sealed class FailsOnce(ParsedEventInboxHandler inner, AeroScanDataContext db, Faults faults) : IInboxHandler
    {
        public bool CanHandle(string type, int version) => inner.CanHandle(type, version);

        public async Task<InboxResult> HandleAsync(MessageEnvelope message, CancellationToken ct)
        {
            faults.Calls++;
            var result = await inner.HandleAsync(message, ct);
            if (faults.Calls == 1)
                await db.Database.ExecuteSqlRawAsync("DO $$ BEGIN RAISE EXCEPTION 'serialization' USING ERRCODE = '40001'; END $$", ct);
            return result;
        }
    }

    private sealed class Faults
    {
        public int Calls { get; set; }
    }

    private sealed class Host : IAsyncDisposable
    {
        private readonly ServiceProvider _provider;
        private readonly string _connectionString;

        public Clock Clock { get; } = new();
        public Faults Faults { get; } = new();
        public Faults SyncFaults { get; } = new();
        public Tenants Tenants { get; } = new();
        public IServiceProvider Services => _provider;

        public Host(string connectionString, bool transientFault = false, Action<IServiceCollection>? configure = null)
        {
            _connectionString = connectionString;
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSingleton<TimeProvider>(Clock);
            services.AddSingleton<ITenantContext>(new Tenant(connectionString));
            services.AddSingleton<ITenantStore>(Tenants);
            services.AddHttpContextAccessor();
            services.AddScoped<QueryCollector>();
            services.AddScannerInfrastructure();
            services.AddScannerApplication();
            services.AddParsedEventInbox(new ConfigurationBuilder().Build());
            services.AddFlightUpdateInbox();
            services.AddScoped<FlightSyncService>();
            services.AddScoped<IFlightSyncService>(sp => new FailingSync(sp.GetRequiredService<FlightSyncService>(), SyncFaults));
            services.Configure<InboxOptions>(o => { o.MaxAttempts = 2; o.RetryDelay = TimeSpan.Zero; });
            if (transientFault)
            {
                services.Remove(services.Single(d => d.ImplementationType == typeof(ParsedEventInboxHandler)));
                services.AddSingleton(Faults);
                services.AddScoped<ParsedEventInboxHandler>();
                services.AddScoped<IInboxHandler, FailsOnce>();
            }
            configure?.Invoke(services);
            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public ValueTask DisposeAsync() => _provider.DisposeAsync();

        public InboxWorker Worker() => ActivatorUtilities.CreateInstance<InboxWorker>(_provider);

        public Task<bool> AcceptAsync(MessageEnvelope envelope) => AcceptAsync(ParserEnvelopes.Source, envelope);

        public async Task<bool> AcceptAsync(string source, MessageEnvelope envelope)
        {
            await using var scope = _provider.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<IInboxStore>().AcceptAsync(source, envelope, Ct);
        }

        public Task<AcceptResult> PumpAsync(FakeClient client, AcceptInInbox? accept = null)
        {
            var pump = new ParserFeedPump(Options.Create(new TextMessageParserSourceOptions()), Clock, NullLogger<ParserFeedPump>.Instance);
            return pump.PumpToInboxAsync(_tenant, client, accept ?? AcceptAsync, Ct);
        }

        public Task<InboxRunResult> ProcessAsync() =>
            _provider.GetRequiredService<InboxProcessor>().ProcessAsync(_ => new(_provider.CreateAsyncScope()), Ct);

        public Task<InboxStep> StepAsync() =>
            _provider.GetRequiredService<InboxProcessor>().ProcessNextAsync(_ => new(_provider.CreateAsyncScope()), Ct);

        public async Task SyncAsync(params SyncedFlight[] flights)
        {
            await using var scope = _provider.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IFlightSyncService>().ApplyAsync(flights, Ct);
        }

        public async Task<int> PurgeAsync()
        {
            await using var scope = _provider.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<IInboxStore>().PurgeAsync(Clock.Now, Ct);
        }

        public async Task<T> QueryAsync<T>(Func<AeroScanDataContext, Task<T>> query)
        {
            await using var db = ScannerPostgresFixture.CreateContext(_connectionString);
            return await query(db);
        }

        public Task<List<InboxMessage>> RowsAsync() => QueryAsync(db => db.InboxMessageSet.AsNoTracking().OrderBy(m => m.Id).ToListAsync(Ct));

        public async Task<List<InboxStatus>> StatusesAsync() => [.. (await RowsAsync()).Select(r => r.Status)];

        public Task<List<TrackingEventType>> HistoryAsync() =>
            QueryAsync(db => db.BagTrackingEventSet.OrderBy(h => h.Id).Select(h => h.EventType).ToListAsync(Ct));
    }

    private async Task<Host> HostAsync(bool transientFault = false) => new(await postgres.CreateMigratedDatabaseAsync(), transientFault);

    private static SyncedFlight Departure(string number = "400", int days = 0) =>
        new(FlightStatusMap.Departure, $"D{number}-{days}", "TK", number, _received.AddDays(days).AddHours(3), null, "JFK", null, null, null, null, null);

    private static SyncedFlight Arriving(int days) =>
        new(FlightStatusMap.Arrival, $"A{days}", "TK", "100", _received.AddDays(days).AddHours(3), null, "JFK", null, null, null, null, null);

    private static ParsedMessageResponse Bag(long id, string type = "BSM", string tag = _tag, string seat = "12A", string number = "400", int days = 0) =>
        new(id, id, type, null, 'L', "IST", "TK", number, "12NOV", "JFK", true, true, null, [tag], [],
            type is "BSM" or "BSMCHG" ? new ParsedPassengerResponse('C', "DOE/JOHN", "001", "123", 'Y', null, seat) : null,
            null, _received, FlightDay: _day.AddDays(days));

    private static ArrivalBaggageEventResponse ArrivalBag(long id, string type = "BSM") =>
        new(id, id, type, _received, null, 'X', "IST", "TK", "100", "12NOV", "JFK", 'Y', _tag, null, [],
            type == "BSM" ? new ParsedPassengerResponse('C', "DOE/JOHN", "001", "123", 'Y', null, "12A") : null, null, _received, _day);

    private static FlightEventResponse Fom(long id) =>
        new(id, id, "FOM", _received, null, 'L', "TK", "400", "12NOV", "IST", "JFK", "JFK", "JFK", ["JFK"], _received, _day);

    private static FakeClient Feed(params ParsedMessageResponse[] bags)
    {
        var client = new FakeClient();
        client.Bags.AddRange(bags);
        return client;
    }

    [Fact(DisplayName = "An event is stored once: delivered again, it is acknowledged as a duplicate and applied once")]
    public async Task Duplicate_is_stored_once()
    {
        await using var host = await HostAsync();
        await host.SyncAsync(Departure());
        var client = Feed(Bag(1));

        Assert.Equal(new AcceptResult(1, 1, 0, 0), await host.PumpAsync(client));
        client.AckedBags.Clear();
        Assert.Equal(new AcceptResult(1, 0, 1, 0), await host.PumpAsync(client));
        Assert.Equal([1L], client.AckedBags);
        await host.ProcessAsync();

        var row = Assert.Single(await host.RowsAsync());
        Assert.Equal(InboxStatus.Processed, row.Status);
        Assert.Equal(MessageIds.For(_tenant, MessageStreams.Departure, 1), row.MessageId);
        Assert.Equal("departure:TK400:2026-11-12", row.OrderingKey);
        Assert.Equal([TrackingEventType.BsmReceived], await host.HistoryAsync());
    }

    [Fact(DisplayName = "A stop between storing and acknowledging applies the event once")]
    public async Task Crash_before_the_acknowledgement()
    {
        await using var host = await HostAsync();
        await host.SyncAsync(Departure());
        var client = Feed(Bag(1));
        client.FailNextAcknowledge = true;

        await Assert.ThrowsAsync<HttpRequestException>(() => host.PumpAsync(client));
        await host.ProcessAsync();
        await host.PumpAsync(client);
        await host.ProcessAsync();

        Assert.Equal([1L], client.AckedBags);
        Assert.Equal([InboxStatus.Processed], await host.StatusesAsync());
        Assert.Equal([TrackingEventType.BsmReceived], await host.HistoryAsync());
    }

    [Fact(DisplayName = "A BSM before its flight waits and holds back its change; the flight sync wakes it and both are applied in order")]
    public async Task Bsm_before_its_flight()
    {
        await using var host = await HostAsync();
        var client = Feed(Bag(1), Bag(2, "BSMCHG", seat: "14C"));
        client.Flights.Add(Fom(1));
        await host.PumpAsync(client);
        Assert.Equal([1L, 2], client.AckedBags);

        await host.ProcessAsync();
        var rows = await host.RowsAsync();
        Assert.Equal([InboxStatus.Waiting, InboxStatus.Waiting, InboxStatus.Pending], rows.Select(r => r.Status));
        Assert.All(rows.Take(2), r => Assert.Equal("flight:departure:TK400", r.WaitingFor));
        Assert.True(rows[1].BlocksKey);

        await host.SyncAsync(Departure());
        await host.ProcessAsync();

        Assert.All(await host.StatusesAsync(), s => Assert.Equal(InboxStatus.Processed, s));
        Assert.Equal([TrackingEventType.BsmReceived, TrackingEventType.BsmChanged], await host.HistoryAsync());
        await host.QueryAsync(async db =>
        {
            Assert.Equal("14C", (await db.DepartureFlightPassengerSet.SingleAsync(Ct)).Seat);
            Assert.Equal("OPEN", (await db.DepartureFlightSet.SingleAsync(Ct)).BaggageState);
            return true;
        });
    }

    [Fact(DisplayName = "A BSM DEL behind a waiting BSM does not overtake it, however often it is retried")]
    public async Task Delete_does_not_overtake()
    {
        await using var host = await HostAsync();
        await host.PumpAsync(Feed(Bag(1), Bag(2, "BSMDEL")));
        await host.ProcessAsync();
        host.Clock.Now = host.Clock.Now.AddMinutes(6);
        await host.ProcessAsync();
        Assert.Equal([InboxStatus.Waiting, InboxStatus.Pending], await host.StatusesAsync());

        await host.SyncAsync(Departure());
        await host.ProcessAsync();

        Assert.Equal([TrackingEventType.BsmReceived, TrackingEventType.BsmDeleted], await host.HistoryAsync());
        Assert.True(await host.QueryAsync(db => db.DepartureBagSet.Select(b => b.IsDeleted).SingleAsync(Ct)));
    }

    [Fact(DisplayName = "An early message for next week's flight does not hold back today's flight of the same number")]
    public async Task Next_week_does_not_block_today()
    {
        await using var host = await HostAsync();
        await host.SyncAsync(Departure());
        await host.PumpAsync(Feed(Bag(1, days: 7, tag: "0220999999"), Bag(2)));
        await host.ProcessAsync();

        Assert.Equal([InboxStatus.Waiting, InboxStatus.Processed], await host.StatusesAsync());
    }

    [Fact(DisplayName = "A message waiting for its bag does not block the BSM behind it, which wakes it")]
    public async Task Waiting_for_a_bag_does_not_block_the_bsm()
    {
        await using var host = await HostAsync();
        await host.SyncAsync(Departure());
        await host.PumpAsync(Feed(Bag(1, "BUM")));
        await host.ProcessAsync();
        var waiting = Assert.Single(await host.RowsAsync());
        Assert.Equal("bag:" + _tag, waiting.WaitingFor);
        Assert.False(waiting.BlocksKey);

        await host.PumpAsync(Feed(Bag(2)));
        await host.ProcessAsync();

        Assert.All(await host.StatusesAsync(), s => Assert.Equal(InboxStatus.Processed, s));
        Assert.Equal([TrackingEventType.BsmReceived, TrackingEventType.UnloadRequested], await host.HistoryAsync());
    }

    [Fact(DisplayName = "An arrival BSM DEL for a bag not there yet waits for it, and the arrival BSM wakes it")]
    public async Task Arrival_delete_before_its_bsm()
    {
        await using var host = await HostAsync();
        await host.SyncAsync(Arriving(0));
        var client = new FakeClient();
        client.Arrivals.Add(ArrivalBag(1, "BSMDEL"));
        await host.PumpAsync(client);
        await host.ProcessAsync();
        Assert.Equal("bag:" + _tag, Assert.Single(await host.RowsAsync()).WaitingFor);

        client.Arrivals.Add(ArrivalBag(2));
        await host.PumpAsync(client);
        await host.ProcessAsync();

        Assert.All(await host.StatusesAsync(), s => Assert.Equal(InboxStatus.Processed, s));
        Assert.True(await host.QueryAsync(db => db.ArrivalBagSet.Select(b => b.IsDeleted).SingleAsync(Ct)));
    }

    [Fact(DisplayName = "While the arrival of the configured day is not in the BRS the message waits in the inbox, then goes to that day")]
    public async Task Configured_arrival_missing_waits()
    {
        await using var host = await HostAsync();
        await host.QueryAsync(async db =>
        {
            db.ArrivalDayOffsetSet.Add(ArrivalDayOffset.Create("TK", "100", 1));
            return await db.SaveChangesAsync(Ct);
        });
        await host.SyncAsync(Arriving(0));
        var client = new FakeClient();
        client.Arrivals.Add(ArrivalBag(1));
        await host.PumpAsync(client);
        await host.ProcessAsync();

        var waiting = Assert.Single(await host.RowsAsync());
        Assert.Equal(InboxStatus.Waiting, waiting.Status);
        Assert.Equal("flight:arrival:TK100", waiting.WaitingFor);

        await host.SyncAsync(Arriving(1));
        await host.ProcessAsync();

        Assert.Equal([InboxStatus.Processed], await host.StatusesAsync());
        Assert.Equal("A1", await host.QueryAsync(db => db.ArrivalBagSet
            .Join(db.ArrivalFlightSet, b => b.FlightPassenger.FlightId, f => f.Id, (b, f) => f.RemoteSystemId).SingleAsync(Ct)));
    }

    [Fact(DisplayName = "A BPM changes no bag status and wakes nothing")]
    public async Task Bpm_changes_nothing()
    {
        await using var host = await HostAsync();
        await host.SyncAsync(Departure(), Arriving(0));
        var client = Feed(Bag(1));
        client.Arrivals.Add(ArrivalBag(1));
        await host.PumpAsync(client);
        await host.ProcessAsync();
        await host.QueryAsync(async db =>
        {
            (await db.DepartureBagSet.SingleAsync(Ct)).Load(null, "agent");
            return await db.SaveChangesAsync(Ct);
        });

        client.Bags.Add(Bag(2, "BUM", tag: "0220777777"));
        await host.PumpAsync(client);
        client.Bags.Add(Bag(3, "BPM"));
        client.Bags.Add(Bag(4, "BPM", tag: "0220777777"));
        client.Arrivals.Add(ArrivalBag(2, "BPM"));
        await host.PumpAsync(client);
        await host.ProcessAsync();

        var rows = await host.RowsAsync();
        Assert.Equal(3, rows.Count(r => r.Status == InboxStatus.Skipped));
        Assert.Equal("bag:0220777777", Assert.Single(rows, r => r.Status == InboxStatus.Waiting).WaitingFor);
        Assert.Equal(DepartureBaggageStatus.Loaded, await host.QueryAsync(db => db.DepartureBagSet.Select(b => b.DepartureBaggageStatus).SingleAsync(Ct)));
        Assert.Equal(ArrivalBaggageStatus.Waiting, await host.QueryAsync(db => db.ArrivalBagSet.Select(b => b.ArrivalBaggageStatus).SingleAsync(Ct)));
    }

    [Fact(DisplayName = "A message that always fails goes dead and the ones of its flight behind it are applied")]
    public async Task Poison_goes_dead()
    {
        await using var host = await HostAsync();
        await host.SyncAsync(Departure());
        var good = ParserEnvelopes.For(_tenant, Bag(2));
        var poison = ParserEnvelopes.For(_tenant, Bag(1)) with { Data = JsonSerializer.SerializeToElement("not a bag event") };
        await host.AcceptAsync(poison);
        await host.AcceptAsync(good);

        var run = await host.ProcessAsync();

        Assert.Equal((1, 1, 1), (run.Failed, run.Dead, run.Processed));
        var rows = await host.RowsAsync();
        Assert.Equal([InboxStatus.Dead, InboxStatus.Processed], rows.Select(r => r.Status));
        Assert.NotNull(rows[0].LastError);
        Assert.Equal([TrackingEventType.BsmReceived], await host.HistoryAsync());
    }

    [Fact(DisplayName = "Two processors on one database never apply a message twice")]
    public async Task Two_processors()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await using var first = new Host(cs);
        await using var second = new Host(cs);
        await first.SyncAsync(Departure());
        await first.PumpAsync(Feed([.. Enumerable.Range(1, 40).Select(i => Bag(i, tag: $"02201000{i:00}"))]));

        int one = 0, two = 0;
        for (var round = 0; round < 200 && one + two < 40; round++)
        {
            var runs = await Task.WhenAll(Task.Run(first.ProcessAsync, Ct), Task.Run(second.ProcessAsync, Ct));
            one += runs[0].Processed;
            two += runs[1].Processed;
        }

        Assert.Equal(40, one + two);
        Assert.Equal(40, (await first.HistoryAsync()).Count);
        Assert.Equal(40, await first.QueryAsync(db => db.DepartureBagSet.CountAsync(Ct)));
        Assert.All(await first.StatusesAsync(), s => Assert.Equal(InboxStatus.Processed, s));
    }

    [Fact(DisplayName = "A transient database error retries the whole message, which takes effect once and counts no attempt")]
    public async Task Transient_error_retries()
    {
        await using var host = await HostAsync(transientFault: true);
        await host.SyncAsync(Departure());
        await host.PumpAsync(Feed(Bag(1)));

        var run = await host.ProcessAsync();

        Assert.Equal((1, 0), (run.Processed, run.Failed));
        Assert.Equal(2, host.Faults.Calls);
        Assert.Equal(0, Assert.Single(await host.RowsAsync()).Attempts);
        Assert.Equal([TrackingEventType.BsmReceived], await host.HistoryAsync());
    }

    [Fact(DisplayName = "A waiting message expires seven days after the flight date, releases the ones behind it and is purged later")]
    public async Task Expiry()
    {
        await using var host = await HostAsync();
        await host.PumpAsync(Feed(Bag(1), Bag(2, "BPM")));
        host.Clock.Now = new DateTimeOffset(2026, 11, 18, 23, 0, 0, TimeSpan.Zero);
        await host.ProcessAsync();
        Assert.Equal([InboxStatus.Waiting, InboxStatus.Pending], await host.StatusesAsync());

        host.Clock.Now = new DateTimeOffset(2026, 11, 19, 0, 10, 0, TimeSpan.Zero);
        await host.ProcessAsync();
        Assert.Equal([InboxStatus.Expired, InboxStatus.Skipped], await host.StatusesAsync());

        host.Clock.Now = host.Clock.Now.AddDays(29);
        Assert.Equal(0, await host.PurgeAsync());
        host.Clock.Now = host.Clock.Now.AddDays(2);
        Assert.Equal(2, await host.PurgeAsync());
    }

    [Fact(DisplayName = "An event that cannot be stored stays unconsumed and nothing of its flight gets in ahead of it")]
    public async Task Failed_accept_holds_back_its_key()
    {
        await using var host = await HostAsync();
        var client = Feed(Bag(1), Bag(2, "BSMDEL"), Bag(3, number: "500"));
        var first = MessageIds.For(_tenant, MessageStreams.Departure, 1);

        var result = await host.PumpAsync(client, m => m.MessageId == first ? throw new InvalidOperationException("boom") : host.AcceptAsync(m));

        Assert.Equal(new AcceptResult(3, 1, 0, 1), result);
        Assert.Equal([3L], client.AckedBags);
        await host.PumpAsync(client);
        Assert.Equal([3L, 1, 2], client.AckedBags);
    }

    [Fact(DisplayName = "The worker of the DataExchange applies what is in the inbox of a Scanner tenant")]
    public async Task Worker_processes_the_inbox()
    {
        await using var host = await HostAsync();
        await host.SyncAsync(Departure());
        await host.PumpAsync(Feed(Bag(1)));
        using var worker = host.Worker();

        await worker.StartAsync(Ct);
        for (var i = 0; i < 300 && (await host.StatusesAsync())[0] != InboxStatus.Processed; i++)
            await Task.Delay(100, Ct);
        await worker.StopAsync(Ct);

        Assert.Equal([InboxStatus.Processed], await host.StatusesAsync());
    }
}
