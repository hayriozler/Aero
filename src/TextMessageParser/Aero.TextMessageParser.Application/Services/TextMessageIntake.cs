using Aero.TextMessageParser.Application.Persistence;
using Aero.TextMessageParser.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Aero.TextMessageParser.Application.Services;

/// <summary>The outcome of storing a received text message.</summary>
/// <param name="Id">Id of the stored text message: the new one, or the one the same text was stored as before.</param>
/// <param name="IsDuplicate">The same text (same sender, same message type) was received within the duplicate window; nothing new was stored.</param>
/// <param name="AckRequest">The acknowledgement request of the .V element (for example 'Y'), when the text has one.</param>
public sealed record TextMessageIntakeResult(long Id, bool IsDuplicate, char? AckRequest);

public interface ITextMessageIntake
{
    Task<TextMessageIntakeResult> StoreAsync(TextMessage message, CancellationToken cancellationToken);
}

/// <summary>
/// Append-only log of received texts with duplicate detection. A text is a duplicate of the newest row with the same sender,
/// message type and hash when that row was last received within <see cref="DuplicateDetectionOptions.Window"/>; otherwise it
/// is a new message and gets a row with the next <see cref="TextMessage.DedupSequence"/>. The unique index on (sender, message
/// type, text hash, sequence) is the guard: two copies arriving together take the same sequence, the insert that loses fails
/// on it and is then counted as a duplicate of the winner.
/// </summary>
public sealed class TextMessageIntake(ITextMessageParserDbContext db, IOptions<DuplicateDetectionOptions> options) : ITextMessageIntake
{
    public async Task<TextMessageIntakeResult> StoreAsync(TextMessage message, CancellationToken cancellationToken)
    {
        var ack = ReadAckRequest(message.Message);

        // Most duplicates are found here; the unique index only matters for two copies arriving at the same time.
        var latest = await FindLatestAsync(message, cancellationToken);
        if (latest is not null && IsWithinWindow(latest, message)
            && await db.RegisterDuplicateAsync(latest.Id, message.ReceivedAtUtc, cancellationToken))
            return new TextMessageIntakeResult(latest.Id, true, ack);

        if (latest is not null)
            message.FollowsEarlierText(latest.DedupSequence);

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
            var winner = await FindLatestAsync(message, cancellationToken);
            if (winner is null || !IsWithinWindow(winner, message))
                throw;
            await db.RegisterDuplicateAsync(winner.Id, message.ReceivedAtUtc, cancellationToken);
            return new TextMessageIntakeResult(winner.Id, true, ack);
        }
    }

    private sealed record StoredText(long Id, int DedupSequence, DateTime LastReceivedAt);

    // Measured from the last receipt, not the first: a sender that keeps retransmitting never gets the text applied again.
    private bool IsWithinWindow(StoredText stored, TextMessage message) =>
        message.ReceivedAtUtc - stored.LastReceivedAt <= options.Value.Window;

    private Task<StoredText?> FindLatestAsync(TextMessage message, CancellationToken cancellationToken) =>
        db.TextMessages
            .AsNoTracking()
            .Where(m => m.SenderKey == message.SenderKey && m.MessageType == message.MessageType && m.TextHash == message.TextHash)
            .OrderByDescending(m => m.DedupSequence)
            .Select(m => new StoredText(m.Id, m.DedupSequence, m.LastReceivedAt))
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
