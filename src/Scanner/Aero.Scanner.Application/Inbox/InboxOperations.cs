using System.Text.Json;
using Aero.Scanner.Application.Interfaces;
using Aero.Scanner.Application.TextMessages.Handlers;
using Aero.Shared.Contracts.Messaging;
using Aero.Shared.Messaging;
using Microsoft.EntityFrameworkCore;

namespace Aero.Scanner.Application.Inbox;

public sealed record InboxStatusCount(InboxStatus Status, int Count, DateTimeOffset OldestReceivedAtUtc);

/// <summary>An inbox row without its payload. <see cref="Error"/> is already safe to show.</summary>
public sealed record InboxEntry(
    long Id, string Source, Guid MessageId, string Type, int Version, string OrderingKey, DateTimeOffset OccurredAtUtc,
    DateTimeOffset ReceivedAtUtc, bool Replay, InboxStatus Status, string? WaitingFor, bool BlocksKey, int Attempts,
    DateTimeOffset? NextAttemptAtUtc, DateTimeOffset? ProcessedAtUtc, string? Error, bool LaterMessagesApplied);

/// <param name="Id">The message.</param>
/// <param name="Type">The inbox type: a bag event or a flight update.</param>
/// <param name="MessageType">Of a bag event: BSM, BUM..., null when it cannot be told. Null for a flight update.</param>
/// <param name="LaterMessagesApplied">As on <see cref="InboxEntry"/>.</param>
public sealed record InboxUnconfirmed(long Id, string Type, string? MessageType, bool LaterMessagesApplied);

/// <param name="Requeued">Pending again.</param>
/// <param name="NotRequeued">Unknown, or not dead or expired.</param>
/// <param name="Unconfirmed">The ones that needed confirming. When there is one, nothing was requeued.</param>
public sealed record InboxRequeue(
    IReadOnlyList<long> Requeued, IReadOnlyList<long> NotRequeued, IReadOnlyList<InboxUnconfirmed> Unconfirmed);

/// <summary>What the health of the inbox is judged by.</summary>
/// <param name="Counts">The statuses that need watching: pending, waiting, dead and expired.</param>
/// <param name="OldestDuePendingAtUtc">The oldest pending message that no waiting one holds back.</param>
/// <param name="OldestFlightWaitAtUtc">The oldest message that waits for its flight.</param>
/// <param name="RecentlyDead">Messages that went dead recently and still are.</param>
/// <param name="RecentlyExpired">Messages that expired recently and still are.</param>
public sealed record InboxMeasure(
    IReadOnlyList<InboxStatusCount> Counts, DateTimeOffset? OldestDuePendingAtUtc, DateTimeOffset? OldestFlightWaitAtUtc,
    int RecentlyDead, int RecentlyExpired);

/// <summary>
/// What an operator may see and do with the inbox of the tenant of the current scope; every tenant has its own database. The
/// receipts of handheld scans share the table and are left out of everything here: they record what was done, and nothing
/// may run them.
/// </summary>
public sealed class InboxOperations(IScannerDbContext db, IInboxStore inbox)
{
    private const string _scanTypes = "scan.";
    private const string _flightWaits = "flight:";

    private IQueryable<InboxMessage> Messages => db.InboxMessageSet.AsNoTracking().Where(m => !m.Type.StartsWith(_scanTypes));

    public Task<IReadOnlyList<InboxStatusCount>> CountAsync(CancellationToken ct) => CountAsync(Messages, ct);

    /// <summary>The messages of one status, oldest first, from the id after <paramref name="afterId"/>.</summary>
    public async Task<IReadOnlyList<InboxEntry>> ListAsync(InboxStatus status, string? source, string? type, long afterId, int limit,
        CancellationToken ct)
    {
        var query = Messages.Where(m => m.Status == status && m.Id > afterId);
        if (!string.IsNullOrWhiteSpace(source))
            query = query.Where(m => m.Source == source);
        if (!string.IsNullOrWhiteSpace(type))
            query = query.Where(m => m.Type == type);

        // Without the payload, which is not even read.
        var rows = await query.OrderBy(m => m.Id).Take(limit)
            .Select(m => new
            {
                m.Id,
                m.Source,
                m.MessageId,
                m.Type,
                m.Version,
                m.OrderingKey,
                m.OccurredAtUtc,
                m.ReceivedAtUtc,
                m.Replay,
                m.Status,
                m.WaitingFor,
                m.BlocksKey,
                m.Attempts,
                m.NextAttemptAtUtc,
                m.ProcessedAtUtc,
                m.LastError
            })
            .ToListAsync(ct);

        var applied = await LastAppliedAsync([.. rows.Select(r => r.OrderingKey)], ct);

        return [.. rows.Select(m => new InboxEntry(m.Id, m.Source, m.MessageId, m.Type, m.Version, m.OrderingKey, m.OccurredAtUtc,
            m.ReceivedAtUtc, m.Replay, m.Status, m.WaitingFor, m.BlocksKey, m.Attempts, m.NextAttemptAtUtc, m.ProcessedAtUtc,
            InboxErrors.Shown(m.LastError), applied.TryGetValue(m.OrderingKey, out var last) && last > m.Id))];
    }

    /// <summary>The status of a message; null when there is none with this id (a scan receipt is none).</summary>
    public Task<InboxStatus?> StatusOfAsync(long id, CancellationToken ct) =>
        Messages.Where(m => m.Id == id).Select(m => (InboxStatus?)m.Status).FirstOrDefaultAsync(ct);

    /// <summary>
    /// Puts the dead and expired ones of these messages back, all in one statement, so that the processor takes them oldest
    /// first. The others are left as they are. A message that changes bags, and a flight update, needs
    /// <paramref name="confirmed"/>: without it, one such message among them means that none is requeued.
    /// </summary>
    public async Task<InboxRequeue> RequeueAsync(IReadOnlyCollection<long> ids, bool confirmed, CancellationToken ct)
    {
        // The payload is read to tell the message type, and goes no further.
        var candidates = await Messages
            .Where(m => ids.Contains(m.Id) && (m.Status == InboxStatus.Dead || m.Status == InboxStatus.Expired))
            .OrderBy(m => m.Id)
            .Select(m => new { m.Id, m.Type, m.OrderingKey, m.Payload })
            .ToListAsync(ct);
        List<long> found = [.. candidates.Select(c => c.Id)];
        List<long> notFound = [.. ids.Distinct().Except(found).Order()];

        if (!confirmed)
        {
            var risky = candidates
                .Select(c => new
                {
                    c.Id,
                    c.Type,
                    c.OrderingKey,
                    MessageType = IsBagEvent(c.Type) ? BagMessageType(c.Payload) : null
                })
                .Where(c => IsFlightUpdate(c.Type)
                    || (IsBagEvent(c.Type) && (c.MessageType is null || !ParserHandlers.BagTypesWithoutEffect.Contains(c.MessageType))))
                .ToList();
            if (risky.Count > 0)
            {
                var applied = await LastAppliedAsync([.. risky.Select(r => r.OrderingKey)], ct);
                return new InboxRequeue([], notFound, [.. risky.Select(r => new InboxUnconfirmed(
                    r.Id, r.Type, r.MessageType, applied.TryGetValue(r.OrderingKey, out var last) && last > r.Id))]);
            }
        }

        // Only what was looked at above.
        if (found.Count > 0)
            await inbox.RequeueAsync(found, ct);
        return new InboxRequeue(found, notFound, []);
    }

    private static bool IsBagEvent(string type) => type is MessageTypes.DepartureBaggage or MessageTypes.ArrivalBaggage;

    // An update the BRS could not read has a type of its own, which no handler takes.
    public static bool IsFlightUpdate(string type) => type is MessageTypes.FlightUpdated or MessageTypes.FlightDeleted;

    // The newest applied message of each ordering key, of those the inbox still has.
    private async Task<Dictionary<string, long>> LastAppliedAsync(List<string> orderingKeys, CancellationToken ct)
    {
        var keys = orderingKeys.Distinct().ToList();
        return keys.Count == 0
            ? []
            : await Messages.Where(m => m.Status == InboxStatus.Processed && keys.Contains(m.OrderingKey))
                .GroupBy(m => m.OrderingKey)
                .Select(g => new { g.Key, Last = g.Max(m => m.Id) })
                .ToDictionaryAsync(g => g.Key, g => g.Last, ct);
    }

    // The parser's message type of a bag event. Only a known one is given out; anything else in a payload stays there.
    private static string? BagMessageType(string payload)
    {
        using var envelope = JsonDocument.Parse(payload);
        if (!envelope.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object
            || !data.TryGetProperty("messageType", out var type) || type.ValueKind != JsonValueKind.String)
            return null;
        var name = type.GetString()!.ToUpperInvariant();
        return name is "BSM" or "BSMCHG" or "BSMDEL" or "BUM" || ParserHandlers.BagTypesWithoutEffect.Contains(name) ? name : null;
    }

    /// <param name="recentSince">Dead and expired messages closed from this moment on count as recent.</param>
    /// <param name="ct">Cancels the queries.</param>
    public async Task<InboxMeasure> MeasureAsync(DateTimeOffset recentSince, CancellationToken ct)
    {
        var messages = Messages;
        var counts = await CountAsync(messages.Where(m => m.Status != InboxStatus.Processed && m.Status != InboxStatus.Skipped), ct);

        var oldestDue = await messages
            .Where(m => m.Status == InboxStatus.Pending && !messages.Any(e =>
                e.OrderingKey == m.OrderingKey && e.Id < m.Id && e.Status == InboxStatus.Waiting && e.BlocksKey))
            .MinAsync(m => (DateTimeOffset?)m.ReceivedAtUtc, ct);
        var oldestFlightWait = await messages
            .Where(m => m.Status == InboxStatus.Waiting && m.WaitingFor!.StartsWith(_flightWaits))
            .MinAsync(m => (DateTimeOffset?)m.ReceivedAtUtc, ct);

        var since = recentSince.ToUniversalTime();
        var recentlyDead = await messages.CountAsync(m => m.Status == InboxStatus.Dead && m.ProcessedAtUtc >= since, ct);
        var recentlyExpired = await messages.CountAsync(m => m.Status == InboxStatus.Expired && m.ProcessedAtUtc >= since, ct);

        return new InboxMeasure(counts, oldestDue, oldestFlightWait, recentlyDead, recentlyExpired);
    }

    private static async Task<IReadOnlyList<InboxStatusCount>> CountAsync(IQueryable<InboxMessage> messages, CancellationToken ct)
    {
        var groups = await messages.GroupBy(m => m.Status)
            .Select(g => new { Status = g.Key, Count = g.Count(), Oldest = g.Min(m => m.ReceivedAtUtc) })
            .ToListAsync(ct);
        return [.. groups.OrderBy(g => g.Status).Select(g => new InboxStatusCount(g.Status, g.Count, g.Oldest))];
    }
}
