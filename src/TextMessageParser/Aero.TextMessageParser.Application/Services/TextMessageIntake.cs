using Aero.TextMessageParser.Application.Persistence;
using Aero.TextMessageParser.Domain;
using Microsoft.EntityFrameworkCore;

namespace Aero.TextMessageParser.Application.Services;

/// <summary>The outcome of storing a received text message.</summary>
/// <param name="Id">Id of the stored text message: the new one, or the one the same text was stored as before.</param>
/// <param name="IsDuplicate">The same text (same sender, same message type) was received before; nothing new was stored.</param>
/// <param name="AckRequest">The acknowledgement request of the .V element (for example 'Y'), when the text has one.</param>
public sealed record TextMessageIntakeResult(long Id, bool IsDuplicate, char? AckRequest);

public interface ITextMessageIntake
{
    Task<TextMessageIntakeResult> StoreAsync(TextMessage message, CancellationToken cancellationToken);
}

/// <summary>
/// Append-only log of received texts with duplicate detection. The unique index on (sender, message type, text hash) is the
/// guard: an insert that loses the race fails on it, and is then counted as a duplicate of the winner.
/// </summary>
public sealed class TextMessageIntake(ITextMessageParserDbContext db) : ITextMessageIntake
{
    public async Task<TextMessageIntakeResult> StoreAsync(TextMessage message, CancellationToken cancellationToken)
    {
        var ack = ReadAckRequest(message.Message);

        // Most duplicates are found here; the unique index only matters for two copies arriving at the same time.
        var existingId = await FindExistingIdAsync(message, cancellationToken);
        if (existingId is not null && await db.RegisterDuplicateAsync(existingId.Value, message.ReceivedAtUtc, cancellationToken))
            return new TextMessageIntakeResult(existingId.Value, true, ack);

        db.TextMessages.Add(message);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return new TextMessageIntakeResult(message.Id, false, ack);
        }
        catch (DbUpdateException)
        {
            // Not necessarily the unique index: only treat it as a duplicate when the winner can be found.
            db.TextMessages.Entry(message).State = EntityState.Detached;
            var winner = await FindExistingIdAsync(message, cancellationToken);
            if (winner is null)
                throw;
            await db.RegisterDuplicateAsync(winner.Value, message.ReceivedAtUtc, cancellationToken);
            return new TextMessageIntakeResult(winner.Value, true, ack);
        }
    }

    private Task<long?> FindExistingIdAsync(TextMessage message, CancellationToken cancellationToken) =>
        db.TextMessages
            .AsNoTracking()
            .Where(m => m.SenderKey == message.SenderKey && m.MessageType == message.MessageType && m.TextHash == message.TextHash)
            .Select(m => (long?)m.Id)
            .FirstOrDefaultAsync(cancellationToken);

    // .V/<version><source><airport>/<part>/<reference>/<ack request>
    private static char? ReadAckRequest(string text)
    {
        foreach (var line in text.Split(Consts.LineSeparators, StringSplitOptions.RemoveEmptyEntries))
        {
            var trimmed = line.Trim();
            if (!trimmed.StartsWith(Consts.V, StringComparison.Ordinal))
                continue;
            var fields = trimmed.Split('/');
            return fields.Length > 4 && fields[4].Length > 0 ? fields[4][0] : null;
        }
        return null;
    }
}
