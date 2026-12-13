using Aero.Shared.Contracts.Messaging;
using Aero.Shared.Messaging;
using Aero.TextMessageParser.Application.Persistence;
using Aero.TextMessageParser.Application.Services;
using Aero.TextMessageParser.Domain;
using Microsoft.EntityFrameworkCore;

namespace Aero.TextMessageParser.Application.Publishing;

/// <summary>
/// Publishes the events of one tenant that the broker has not confirmed yet. The event tables are the outbox: an event is
/// written in the same transaction as the parsed data, and <c>IsConsumed</c> is set once the broker has it. An event that was
/// out of order (older than one already applied) is not published, except a BPM, which records what happened to a bag.
/// </summary>
/// <remarks>
/// Each stream is published in id order, one message at a time. The first failure of the broker ends the run, so a later event
/// never gets ahead of an earlier one. An event that cannot be turned into a message stays, and so do the later events of its
/// flight and date. A crash between the broker's confirmation and the mark publishes the event again, with the same id.
/// </remarks>
public sealed class ParsedEventOutbox(ITextMessageParserDbContext db, IParsedEventPublisher publisher, ILogger<ParsedEventOutbox> logger)
{
    private static readonly TimeSpan _markTimeout = TimeSpan.FromSeconds(10);

    private sealed record Pending(long Id, long TextMessageId, string Key, Func<MessageEnvelope> Message);

    /// <summary>Returns how many events the broker confirmed.</summary>
    public async Task<int> PublishAsync(string tenantId, int batchSize, CancellationToken ct)
    {
        var flights = await PublishStreamAsync(tenantId, "flight", batchSize, (after, take) => FlightsAsync(tenantId, after, take, ct), MarkFlightsAsync, ct);
        var departures = await PublishStreamAsync(tenantId, "departure", batchSize, (after, take) => DeparturesAsync(tenantId, after, take, ct), MarkDeparturesAsync, ct);
        var arrivals = await PublishStreamAsync(tenantId, "arrival", batchSize, (after, take) => ArrivalsAsync(tenantId, after, take, ct), MarkArrivalsAsync, ct);
        return flights + departures + arrivals;
    }

    private async Task<int> PublishStreamAsync(string tenantId, string stream, int batchSize,
        Func<long, int, Task<List<Pending>>> read, Func<List<long>, DateTime, CancellationToken, Task> mark, CancellationToken ct)
    {
        var take = Math.Clamp(batchSize, 1, 500);
        var heldBack = new HashSet<string>(StringComparer.Ordinal);
        long cursor = 0;
        var published = 0;

        while (true)
        {
            var batch = await read(cursor, take);
            var confirmed = new List<Pending>();
            try
            {
                foreach (var pending in batch)
                {
                    if (heldBack.Contains(pending.Key))
                        continue;

                    MessageEnvelope message;
                    try
                    {
                        message = pending.Message();
                    }
                    catch (Exception ex)
                    {
                        heldBack.Add(pending.Key);
                        logger.LogError("Tenant {TenantId}: {Stream} event {EventId} cannot be turned into a message; it and the later events of its flight stay unpublished: {Error}. {Stack}",
                            tenantId, stream, pending.Id, InboxErrors.Describe(ex), InboxErrors.StackOf(ex));
                        continue;
                    }

                    await publisher.PublishAsync(message, ct);
                    confirmed.Add(pending);
                }
            }
            finally
            {
                if (confirmed.Count > 0)
                {
                    // Also when stopping or after a failure: what the broker has is marked.
                    using var timeout = new CancellationTokenSource(_markTimeout);
                    await MarkAsync(confirmed, mark, timeout.Token);
                    published += confirmed.Count;
                }
            }

            if (batch.Count < take)
                return published;
            cursor = batch[^1].Id;
        }
    }

    // The mark and ConsumedAt of the text messages commit together: nothing would set ConsumedAt later.
    private Task MarkAsync(List<Pending> confirmed, Func<List<long>, DateTime, CancellationToken, Task> mark, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        List<long> ids = [.. confirmed.Select(p => p.Id)];
        List<long> textMessageIds = [.. confirmed.Select(p => p.TextMessageId).Distinct()];
        return db.ExecuteInTransactionAsync(async token =>
        {
            await mark(ids, now, token);
            await TextMessageConsumption.CompleteAsync(db, textMessageIds, now, token);
        }, ct);
    }

    private async Task<List<Pending>> DeparturesAsync(string tenantId, long afterId, int take, CancellationToken ct)
    {
        var rows = await db.DepartureBaggageEvents.AsNoTracking()
            .Where(e => !e.IsConsumed && (e.Applied || e.MessageType == Consts.BPM) && e.Id > afterId)
            .OrderBy(e => e.Id).Take(take).ToListAsync(ct);
        return [.. rows.Select(e => new Pending(e.Id, e.TextMessageId, Key(e.AirlineCode, e.FlightNumber, e.FlightDate), () => ParsedEventMessages.For(tenantId, e)))];
    }

    private async Task<List<Pending>> ArrivalsAsync(string tenantId, long afterId, int take, CancellationToken ct)
    {
        var rows = await db.ArrivalBaggageEvents.AsNoTracking()
            .Where(e => !e.IsConsumed && (e.Applied || e.MessageType == Consts.BPM) && e.Id > afterId)
            .OrderBy(e => e.Id).Take(take).ToListAsync(ct);
        return [.. rows.Select(e => new Pending(e.Id, e.TextMessageId, Key(e.AirlineCode, e.FlightNumber, e.FlightDate), () => ParsedEventMessages.For(tenantId, e)))];
    }

    private async Task<List<Pending>> FlightsAsync(string tenantId, long afterId, int take, CancellationToken ct)
    {
        var rows = await db.DepartureFlightEvents.AsNoTracking()
            .Include(e => e.Flight).ThenInclude(f => f!.Destinations)
            .Where(e => !e.IsConsumed && e.Applied && e.Id > afterId)
            .OrderBy(e => e.Id).Take(take).ToListAsync(ct);
        return [.. rows.Select(e => new Pending(e.Id, e.TextMessageId, Key(e.AirlineCode, e.FlightNumber, e.FlightDate), () => ParsedEventMessages.For(tenantId, e)))];
    }

    private static string Key(string airline, string number, string date) => $"{airline}{number}:{date}";

    private Task MarkDeparturesAsync(List<long> ids, DateTime at, CancellationToken ct) =>
        db.DepartureBaggageEvents.Where(e => ids.Contains(e.Id) && !e.IsConsumed)
            .ExecuteUpdateAsync(s => s.SetProperty(e => e.IsConsumed, true).SetProperty(e => e.ConsumedAt, (DateTime?)at), ct);

    private Task MarkArrivalsAsync(List<long> ids, DateTime at, CancellationToken ct) =>
        db.ArrivalBaggageEvents.Where(e => ids.Contains(e.Id) && !e.IsConsumed)
            .ExecuteUpdateAsync(s => s.SetProperty(e => e.IsConsumed, true).SetProperty(e => e.ConsumedAt, (DateTime?)at), ct);

    private Task MarkFlightsAsync(List<long> ids, DateTime at, CancellationToken ct) =>
        db.DepartureFlightEvents.Where(e => ids.Contains(e.Id) && !e.IsConsumed)
            .ExecuteUpdateAsync(s => s.SetProperty(e => e.IsConsumed, true).SetProperty(e => e.ConsumedAt, (DateTime?)at), ct);
}
