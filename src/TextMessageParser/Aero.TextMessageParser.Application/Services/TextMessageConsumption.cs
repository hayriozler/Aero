using Aero.TextMessageParser.Application.Persistence;
using Aero.TextMessageParser.Domain;
using Microsoft.EntityFrameworkCore;

namespace Aero.TextMessageParser.Application.Services;

/// <summary>
/// Sets <see cref="TextMessage.ConsumedAt"/> once every event a text message produced (departure and arrival bag events, departure
/// flight events) is confirmed by the broker. Only events that are published count (<c>Applied</c>, and every BPM
/// bag event): an old event with <c>Applied</c> = false is never published and so never waited for. The column is written once (only while it is null), so a later call, a
/// repeated publish or a resend of the same text never moves or resets it.
/// </summary>
public static class TextMessageConsumption
{
    /// <summary>Call after marking events as published; <paramref name="textMessageIds"/> are the messages those events belong to.</summary>
    public static Task<int> CompleteAsync(ITextMessageParserDbContext db, IReadOnlyCollection<long> textMessageIds, DateTime consumedAtUtc,
        CancellationToken cancellationToken)
    {
        if (textMessageIds.Count == 0)
            return Task.FromResult(0);

        // Only a parsed message can be complete, which also keeps a message whose events are still being written out of it.
        return db.TextMessages
            .Where(m => textMessageIds.Contains(m.Id)
                && m.ConsumedAt == null
                && m.ProcessingStatus == TextMessageProcessingStatus.Parsed
                && !db.DepartureBaggageEvents.Any(e => e.TextMessageId == m.Id && (e.Applied || e.MessageType == Consts.BPM) && !e.IsConsumed)
                && !db.DepartureFlightEvents.Any(e => e.TextMessageId == m.Id && e.Applied && !e.IsConsumed)
                && !db.ArrivalBaggageEvents.Any(e => e.TextMessageId == m.Id && (e.Applied || e.MessageType == Consts.BPM) && !e.IsConsumed))
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.ConsumedAt, (DateTime?)consumedAtUtc), cancellationToken);
    }
}
