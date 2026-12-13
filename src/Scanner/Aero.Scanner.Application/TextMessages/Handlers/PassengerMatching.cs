using Aero.Scanner.Domain.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Aero.Scanner.Application.TextMessages.Handlers;

/// <summary>Which passenger of a flight a baggage message is about. One rule for departure and arrival.</summary>
public static class PassengerMatching
{
    /// <summary>
    /// The security number first, then the sequence number (each unique within the flight). The name counts only for a passenger
    /// that has no other number than the message's, and only when there is one such passenger or one of them has a bag of the
    /// message. Null means a new passenger.
    /// <c>passengers</c> are those of the flight; <c>ownersOfTags</c> gives, of the passenger ids passed to it, the ones with a
    /// bag of a tag of the message.
    /// </summary>
    public static async Task<TPassenger?> FindAsync<TPassenger>(IQueryable<TPassenger> passengers, string name, string? security,
        string? sequence, Func<IReadOnlyList<int>, CancellationToken, Task<List<int>>> ownersOfTags, CancellationToken ct)
        where TPassenger : class, IFlightPassenger
    {
        TPassenger? found = null;
        if (security is not null)
            found = await passengers.FirstOrDefaultAsync(p => p.SecurityNumber == security, ct);
        if (found is null && sequence is not null)
            found = await passengers.FirstOrDefaultAsync(p => p.SequenceNumber == sequence, ct);
        if (found is not null)
            return found;

        // No passenger has a number of the message, so one that has a number of the same kind has another one.
        var named = await passengers
            .Where(p => p.PassengerName == name
                && (security == null || p.SecurityNumber == null)
                && (sequence == null || p.SequenceNumber == null))
            .OrderBy(p => p.Id)
            .ToListAsync(ct);
        if (named.Count <= 1)
            return named.FirstOrDefault();

        var owners = await ownersOfTags([.. named.Select(p => p.Id)], ct);
        return named.FirstOrDefault(p => owners.Contains(p.Id));
    }
}
