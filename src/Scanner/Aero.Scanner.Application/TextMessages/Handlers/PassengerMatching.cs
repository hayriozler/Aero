using Aero.Scanner.Application.Interfaces;
using Aero.Scanner.Domain.Interfaces;
using Aero.TextMessageParser.Contracts.Responses;
using Microsoft.EntityFrameworkCore;

namespace Aero.Scanner.Application.TextMessages.Handlers;

/// <summary>The passenger of a baggage message, cut to what the BRS stores.</summary>
public sealed record MessagePassenger(string Name, string? Security, string? Sequence, string? Seat)
{
    public static MessagePassenger Of(ParsedPassengerResponse passenger, string name) => new(
        BrsOperations.Trim(name, 55)!, BrsOperations.Trim(passenger.SecurityNumber, 5), BrsOperations.Trim(passenger.SequenceNumber, 5),
        BrsOperations.Trim(passenger.SeatNumber, 8));
}

/// <summary>Which passenger of a flight a baggage message is about. One rule for departure and arrival.</summary>
public static class PassengerMatching
{
    /// <summary>
    /// The passenger of the message on the flight: the one it matches (<see cref="FindAsync"/>), updated with
    /// <paramref name="apply"/>, else the new one of <paramref name="create"/>, saved so that its id is set.
    /// <paramref name="tagOwners"/> are the passenger ids of the bags with a tag of the message.
    /// </summary>
    public static async Task<TPassenger> ResolveAsync<TPassenger>(IScannerDbContext db, DbSet<TPassenger> passengers, int flightId,
        MessagePassenger message, IQueryable<int> tagOwners, Func<TPassenger> create, Action<TPassenger> apply, CancellationToken ct)
        where TPassenger : class, IFlightPassenger
    {
        var found = await FindAsync(passengers.Where(p => p.FlightId == flightId), message, tagOwners, ct);
        if (found is not null)
        {
            apply(found);
            return found;
        }

        var passenger = create();
        passengers.Add(passenger);
        await db.SaveChangesAsync(ct); // the bags need its id
        return passenger;
    }

    /// <summary>
    /// The security number first, then the sequence number (each unique within the flight). The name counts only for a passenger
    /// that has no other number than the message's, and only when there is one such passenger or one of them has a bag of the
    /// message. Null means a new passenger.
    /// </summary>
    private static async Task<TPassenger?> FindAsync<TPassenger>(IQueryable<TPassenger> passengers, MessagePassenger message,
        IQueryable<int> tagOwners, CancellationToken ct)
        where TPassenger : class, IFlightPassenger
    {
        var (name, security, sequence, _) = message;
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

        var owners = await tagOwners.ToListAsync(ct);
        return named.FirstOrDefault(p => owners.Contains(p.Id));
    }
}
