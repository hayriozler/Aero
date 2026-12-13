using Aero.Scanner.Application.TextMessages;
using Aero.Scanner.DataExchange.TextMessageParserSource;
using Aero.TextMessageParser.Contracts.Responses;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Aero.Shared.Contracts.Tenancy;

namespace Aero.Scanner.Tests.TextMessageParser;

public class ParserFeedPumpTests
{
    private static readonly DateTime _now = new(2026, 12, 11, 12, 0, 0, DateTimeKind.Utc);

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    internal sealed class FakeClient : Aero.Scanner.Application.TextMessages.ITextMessageParserClient
    {
        public List<ParsedMessageResponse> Bags { get; } = [];
        public List<FlightEventResponse> Flights { get; } = [];
        public List<long> AckedBags { get; } = [];
        public List<long> AckedFlights { get; } = [];
        public List<ArrivalBaggageEventResponse> Arrivals { get; } = [];
        public List<long> AckedArrivals { get; } = [];
        /// <summary>The next acknowledgement fails, as when the process stops between storing and acknowledging.</summary>
        public bool FailNextAcknowledge { get; set; }
        public List<long> Cursors { get; } = [];
        public bool Down { get; set; }

        public Task<IReadOnlyList<ParsedMessageResponse>> GetBagEventsAsync(string tenantId, long afterId, int limit, CancellationToken ct)
        {
            if (Down) throw new HttpRequestException("parser down");
            Cursors.Add(afterId);
            return Task.FromResult<IReadOnlyList<ParsedMessageResponse>>([.. Bags.Where(b => b.Id > afterId && !AckedBags.Contains(b.Id)).OrderBy(b => b.Id).Take(limit)]);
        }

        public Task<IReadOnlyList<FlightEventResponse>> GetFlightEventsAsync(string tenantId, long afterId, int limit, CancellationToken ct) =>
            Down ? throw new HttpRequestException("parser down")
                 : Task.FromResult<IReadOnlyList<FlightEventResponse>>([.. Flights.Where(f => f.Id > afterId && !AckedFlights.Contains(f.Id)).OrderBy(f => f.Id).Take(limit)]);

        public Task<IReadOnlyList<ArrivalBaggageEventResponse>> GetArrivalBagEventsAsync(string tenantId, long afterId, int limit, CancellationToken ct) =>
            Down ? throw new HttpRequestException("parser down")
                 : Task.FromResult<IReadOnlyList<ArrivalBaggageEventResponse>>([.. Arrivals.Where(a => a.Id > afterId && !AckedArrivals.Contains(a.Id)).OrderBy(a => a.Id).Take(limit)]);

        public Task<int> AcknowledgeArrivalBagEventsAsync(string tenantId, IReadOnlyCollection<long> ids, CancellationToken ct)
        {
            AckedArrivals.AddRange(ids);
            return Task.FromResult(ids.Count);
        }

        public Task<int> AcknowledgeBagEventsAsync(string tenantId, IReadOnlyCollection<long> ids, CancellationToken ct)
        {
            if (FailNextAcknowledge)
            {
                FailNextAcknowledge = false;
                throw new HttpRequestException("stopped before the acknowledgement");
            }
            AckedBags.AddRange(ids);
            return Task.FromResult(ids.Count);
        }

        public Task<int> AcknowledgeFlightEventsAsync(string tenantId, IReadOnlyCollection<long> ids, CancellationToken ct)
        {
            AckedFlights.AddRange(ids);
            return Task.FromResult(ids.Count);
        }
    }

    private sealed class FakeApplier(Func<long, ApplyOutcome> outcomeOfBag) : IParsedMessageApplier
    {
        public List<long> Seen { get; } = [];
        public Task<ApplyOutcome> ApplyFlightEventAsync(FlightEventResponse e, CancellationToken ct) => Task.FromResult(ApplyOutcome.Applied);
        public Task<ApplyOutcome> ApplyArrivalBagEventAsync(ArrivalBaggageEventResponse e, CancellationToken ct) => Task.FromResult(ApplyOutcome.Applied);
        public Task<ApplyOutcome> ApplyBagEventAsync(ParsedMessageResponse e, CancellationToken ct)
        {
            Seen.Add(e.Id);
            return Task.FromResult(outcomeOfBag(e.Id));
        }
    }

    private static ParsedMessageResponse Bag(long id, DateTime? created = null) =>
        new(id, id, "BSM", null, 'L', "FRA", "LH", "400", "12NOV", null, true, true, null, ["0220123456"], [], null, null, created ?? _now);

    private static ParserFeedPump Pump(Action<TextMessageParserSourceOptions>? configure = null)
    {
        var options = new TextMessageParserSourceOptions { BatchSize = 2, MaxPagesPerPoll = 10 };
        configure?.Invoke(options);
        var clock = new FixedClock(new DateTimeOffset(_now));
        return new ParserFeedPump(Options.Create(options), clock, NullLogger<ParserFeedPump>.Instance);
    }

    private static ApplyInScope Scope(IParsedMessageApplier applier) => apply => apply(applier);

    [Fact(DisplayName = "The pump pages with afterId through the whole feed, applies each event once and acknowledges the applied and skipped ones")]
    public async Task Pages_and_acknowledges()
    {
        var client = new FakeClient();
        client.Bags.AddRange(Enumerable.Range(1, 5).Select(i => Bag(i)));
        client.Flights.Add(new FlightEventResponse(1, 1, "FOM", _now, null, 'L', "LH", "400", "12NOV", "FRA", null, null, null, [], _now));
        var applier = new FakeApplier(id => id == 2 ? ApplyOutcome.Skipped : ApplyOutcome.Applied);

        var result = await Pump().PumpAsync("t", client, Scope(applier), TestContext.Current.CancellationToken);

        Assert.Equal([1L, 2, 3, 4, 5], applier.Seen);
        Assert.Equal([0L, 2, 4], client.Cursors.Take(3));
        Assert.Equal([1L, 2, 3, 4, 5], client.AckedBags);
        Assert.Equal([1L], client.AckedFlights);
        Assert.Equal(new PumpResult(6, 5, 1, 0, 0, 0), result);
    }

    [Fact(DisplayName = "A deferred event is not acknowledged and does not stop the ones after it; it is offered again in the next poll")]
    public async Task Deferred_stays_unconsumed()
    {
        var client = new FakeClient();
        client.Bags.AddRange(Enumerable.Range(1, 3).Select(i => Bag(i)));
        var applier = new FakeApplier(id => id == 1 ? ApplyOutcome.Deferred : ApplyOutcome.Applied);

        var result = await Pump().PumpAsync("t", client, Scope(applier), TestContext.Current.CancellationToken);

        Assert.Equal([2L, 3], client.AckedBags);
        Assert.Equal(1, result.Deferred);
        var next = await Pump().PumpAsync("t", client, Scope(new FakeApplier(_ => ApplyOutcome.Applied)), TestContext.Current.CancellationToken);
        Assert.Equal([2L, 3, 1], client.AckedBags);
        Assert.Equal(1, next.Applied);
    }

    [Fact(DisplayName = "A deferred event older than the maximum age is acknowledged and dropped")]
    public async Task Old_deferred_is_dropped()
    {
        var client = new FakeClient();
        client.Bags.Add(Bag(1, _now.AddHours(-25)));
        var result = await Pump().PumpAsync("t", client, Scope(new FakeApplier(_ => ApplyOutcome.Deferred)), TestContext.Current.CancellationToken);

        Assert.Equal([1L], client.AckedBags);
        Assert.Equal(1, result.Expired);
    }

    [Fact(DisplayName = "An event that throws is counted, left unconsumed and does not stop the others")]
    public async Task Failing_event_does_not_block_the_feed()
    {
        var client = new FakeClient();
        client.Bags.AddRange(Enumerable.Range(1, 3).Select(i => Bag(i)));
        var applier = new FakeApplier(id => id == 2 ? throw new InvalidOperationException("boom") : ApplyOutcome.Applied);

        var result = await Pump().PumpAsync("t", client, Scope(applier), TestContext.Current.CancellationToken);

        Assert.Equal([1L, 3], client.AckedBags);
        Assert.Equal(1, result.Failed);
    }

    [Fact(DisplayName = "A parser that is down makes the poll throw, so the worker can back off; nothing is acknowledged")]
    public async Task Parser_down_throws()
    {
        var client = new FakeClient { Down = true };
        await Assert.ThrowsAsync<HttpRequestException>(() => Pump().PumpAsync("t", client, Scope(new FakeApplier(_ => ApplyOutcome.Applied)), TestContext.Current.CancellationToken));
        Assert.Empty(client.AckedBags);
    }

    [Fact(DisplayName = "A poll reads at most MaxPagesPerPoll pages per feed")]
    public async Task Page_limit_is_respected()
    {
        var client = new FakeClient();
        client.Bags.AddRange(Enumerable.Range(1, 20).Select(i => Bag(i)));
        await Pump(o => o.MaxPagesPerPoll = 2).PumpAsync("t", client, Scope(new FakeApplier(_ => ApplyOutcome.Applied)), TestContext.Current.CancellationToken);
        Assert.Equal(4, client.AckedBags.Count);
    }

    [Fact(DisplayName = "A tenant is polled only when it has both the text parser and the scanner interface")]
    public void Tenant_filter()
    {
        TenantInfo Tenant(params string[] codes) => new("t", "t", "LTBA", true, [.. codes.Select(c => new TenantInterfaceInfo(c, []))]);
        Assert.True(TextMessageParserSourceOptions.IsEnabledFor(Tenant("SCANNER", "TEXTPARSER")));
        Assert.False(TextMessageParserSourceOptions.IsEnabledFor(Tenant("SCANNER")));
        Assert.False(TextMessageParserSourceOptions.IsEnabledFor(Tenant("TEXTPARSER", "FLIGHT")));
    }
}
