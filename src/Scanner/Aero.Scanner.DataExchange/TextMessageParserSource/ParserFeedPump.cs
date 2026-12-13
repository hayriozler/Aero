using Aero.Scanner.Application.TextMessages;
using Aero.Shared.Contracts.Messaging;
using Aero.Shared.Messaging;
using Microsoft.Extensions.Options;

namespace Aero.Scanner.DataExchange.TextMessageParserSource;

/// <summary>Runs <paramref name="apply"/> with an applier of its own scope (a fresh DbContext), so a failed save cannot affect the next event.</summary>
internal delegate Task<ApplyOutcome> ApplyInScope(Func<IParsedMessageApplier, Task<ApplyOutcome>> apply);

internal sealed record PumpResult(int Read, int Applied, int Skipped, int Deferred, int Failed, int Expired);

/// <summary>Stores a message in the tenant's inbox, committed when it returns. False when it was there already.</summary>
internal delegate Task<bool> AcceptInInbox(MessageEnvelope message);

internal sealed record AcceptResult(int Read, int Accepted, int Duplicates, int Failed);

/// <summary>
/// One poll of one tenant: reads the flight events, then the bag events and then the arrival bag events from the parser with afterId.
/// <see cref="PumpToInboxAsync"/> stores each event in the inbox and then acknowledges it, so "consumed" at the parser means the BRS
/// has it; the inbox applies it. <see cref="PumpAsync"/> is the direct path of UseInbox = false: it applies each event and
/// acknowledges the ones that are done. The order of the feed is kept (id order, and an event is never applied before the one
/// before it was tried). Delivery is at-least-once: an event is acknowledged only after it was saved, and the applier is idempotent.
/// </summary>
/// <remarks>
/// A deferred event (its flight or bag is not in the Scanner yet) and a failed one are not acknowledged, so the parser offers them
/// again in the next poll; the cursor still moves past them within a poll. A parser that cannot be reached throws, the poll of the
/// tenant ends and the worker backs off.
/// </remarks>
internal sealed class ParserFeedPump(IOptions<TextMessageParserSourceOptions> options, TimeProvider clock, ILogger<ParserFeedPump> logger)
{
    private readonly TextMessageParserSourceOptions _options = options.Value;

    // The direct path only: how long an event whose flight or bag never arrives is offered again before it is dropped.
    private static readonly TimeSpan _deferredMaxAge = TimeSpan.FromHours(24);

    public async Task<AcceptResult> PumpToInboxAsync(string tenantId, ITextMessageParserClient client, AcceptInInbox accept, CancellationToken ct)
    {
        var flights = await AcceptFeedAsync(tenantId, "flight",
            (after, limit) => client.GetFlightEventsAsync(tenantId, after, limit, ct),
            ids => client.AcknowledgeFlightEventsAsync(tenantId, ids, ct),
            e => e.Id, e => ParserEnvelopes.For(tenantId, e), accept, ct);

        var bags = await AcceptFeedAsync(tenantId, "bag",
            (after, limit) => client.GetBagEventsAsync(tenantId, after, limit, ct),
            ids => client.AcknowledgeBagEventsAsync(tenantId, ids, ct),
            e => e.Id, e => ParserEnvelopes.For(tenantId, e), accept, ct);

        var arrivals = await AcceptFeedAsync(tenantId, "arrival bag",
            (after, limit) => client.GetArrivalBagEventsAsync(tenantId, after, limit, ct),
            ids => client.AcknowledgeArrivalBagEventsAsync(tenantId, ids, ct),
            e => e.Id, e => ParserEnvelopes.For(tenantId, e), accept, ct);

        return new AcceptResult(flights.Read + bags.Read + arrivals.Read, flights.Accepted + bags.Accepted + arrivals.Accepted,
            flights.Duplicates + bags.Duplicates + arrivals.Duplicates, flights.Failed + bags.Failed + arrivals.Failed);
    }

    private async Task<AcceptResult> AcceptFeedAsync<T>(string tenantId, string feed,
        Func<long, int, Task<IReadOnlyList<T>>> fetch, Func<IReadOnlyCollection<long>, Task<int>> acknowledge,
        Func<T, long> idOf, Func<T, MessageEnvelope> envelopeOf, AcceptInInbox accept, CancellationToken ct)
    {
        var batch = Math.Clamp(_options.BatchSize, 1, 500);
        int read = 0, accepted = 0, duplicates = 0, failed = 0;
        long cursor = 0;
        // The inbox keeps the order of arrival, so nothing may get in ahead of an earlier event of its key that could not be stored.
        var heldBack = new HashSet<string>(StringComparer.Ordinal);

        for (var page = 0; page < Math.Max(1, _options.MaxPagesPerPoll); page++)
        {
            var items = await fetch(cursor, batch);
            if (items.Count == 0)
                break;

            var stored = new List<long>();
            foreach (var item in items)
            {
                var id = idOf(item);
                string? key = null;
                try
                {
                    var envelope = envelopeOf(item);
                    key = envelope.OrderingKey;
                    if (heldBack.Contains(key))
                        continue;
                    if (await accept(envelope))
                        accepted++;
                    else
                        duplicates++;
                    stored.Add(id);
                }
                catch (Exception ex) when (!ct.IsCancellationRequested)
                {
                    failed++;
                    if (key is not null)
                        heldBack.Add(key);
                    logger.LogError("Tenant {TenantId}: storing {Feed} event {EventId} in the inbox failed; it stays unconsumed and is tried again: {Error}. {Stack}",
                        tenantId, feed, id, InboxErrors.Describe(ex), InboxErrors.StackOf(ex));
                }
            }

            read += items.Count;
            if (stored.Count > 0)
                await acknowledge(stored);
            cursor = idOf(items[^1]);
            if (items.Count < batch)
                break;
        }

        return new AcceptResult(read, accepted, duplicates, failed);
    }

    public async Task<PumpResult> PumpAsync(string tenantId, ITextMessageParserClient client, ApplyInScope inScope, CancellationToken ct)
    {
        var flights = await PumpFeedAsync(tenantId, "flight",
            (after, limit) => client.GetFlightEventsAsync(tenantId, after, limit, ct),
            ids => client.AcknowledgeFlightEventsAsync(tenantId, ids, ct),
            e => e.Id, e => e.CreatedAtUtc,
            e => inScope(a => a.ApplyFlightEventAsync(e, ct)), ct);

        var bags = await PumpFeedAsync(tenantId, "bag",
            (after, limit) => client.GetBagEventsAsync(tenantId, after, limit, ct),
            ids => client.AcknowledgeBagEventsAsync(tenantId, ids, ct),
            e => e.Id, e => e.CreatedAtUtc,
            e => inScope(a => a.ApplyBagEventAsync(e, ct)), ct);

        var arrivals = await PumpFeedAsync(tenantId, "arrival bag",
            (after, limit) => client.GetArrivalBagEventsAsync(tenantId, after, limit, ct),
            ids => client.AcknowledgeArrivalBagEventsAsync(tenantId, ids, ct),
            e => e.Id, e => e.CreatedAtUtc,
            e => inScope(a => a.ApplyArrivalBagEventAsync(e, ct)), ct);

        return new PumpResult(flights.Read + bags.Read + arrivals.Read, flights.Applied + bags.Applied + arrivals.Applied, flights.Skipped + bags.Skipped + arrivals.Skipped,
            flights.Deferred + bags.Deferred + arrivals.Deferred, flights.Failed + bags.Failed + arrivals.Failed, flights.Expired + bags.Expired + arrivals.Expired);
    }

    private async Task<PumpResult> PumpFeedAsync<T>(string tenantId, string feed,
        Func<long, int, Task<IReadOnlyList<T>>> fetch, Func<IReadOnlyCollection<long>, Task<int>> acknowledge,
        Func<T, long> idOf, Func<T, DateTime> createdOf, Func<T, Task<ApplyOutcome>> apply, CancellationToken ct)
    {
        var batch = Math.Clamp(_options.BatchSize, 1, 500);
        int read = 0, applied = 0, skipped = 0, deferred = 0, failed = 0, expired = 0;
        long cursor = 0;

        for (var page = 0; page < Math.Max(1, _options.MaxPagesPerPoll); page++)
        {
            var items = await fetch(cursor, batch);
            if (items.Count == 0)
                break;

            var done = new List<long>();
            foreach (var item in items)
            {
                var id = idOf(item);
                try
                {
                    switch (await apply(item))
                    {
                        case ApplyOutcome.Applied:
                            applied++;
                            done.Add(id);
                            break;
                        case ApplyOutcome.Skipped:
                            skipped++;
                            done.Add(id);
                            break;
                        default:
                            if (clock.GetUtcNow().UtcDateTime - createdOf(item) > _deferredMaxAge)
                            {
                                expired++;
                                done.Add(id);
                                logger.LogWarning("Tenant {TenantId}: {Feed} event {EventId} was not applied for {Hours} hours (its flight or bag never arrived); it is acknowledged and dropped.",
                                    tenantId, feed, id, _deferredMaxAge.TotalHours);
                            }
                            else
                                deferred++;
                            break;
                    }
                }
                catch (Exception ex) when (!ct.IsCancellationRequested)
                {
                    failed++;
                    logger.LogError(ex, "Tenant {TenantId}: applying {Feed} event {EventId} failed; it stays unconsumed and is tried again.", tenantId, feed, id);
                }
            }

            read += items.Count;
            if (done.Count > 0)
                await acknowledge(done);
            cursor = idOf(items[^1]);
            if (items.Count < batch)
                break;
        }

        return new PumpResult(read, applied, skipped, deferred, failed, expired);
    }
}
