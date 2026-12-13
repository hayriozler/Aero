using Aero.Scanner.Application.Interfaces;
using Aero.Scanner.Domain.Interfaces;
using Aero.TextMessageParser.Contracts.Responses;
using Microsoft.EntityFrameworkCore;

namespace Aero.Scanner.Application.TextMessages.Handlers;

/// <summary>
/// The passenger of a baggage message, cut to what the BRS stores. <paramref name="IsCorrection"/> is set for a change message
/// (BSM CHG), which may correct the numbers of the passenger of its bags.
/// </summary>
public sealed record MessagePassenger(string Name, string? Security, string? Sequence, string? Seat, bool IsCorrection)
{
    public static MessagePassenger Of(ParsedPassengerResponse passenger, string name, bool isCorrection) => new(
        BrsOperations.Trim(name, 55)!, BrsOperations.Trim(passenger.SecurityNumber, 5), BrsOperations.Trim(passenger.SequenceNumber, 5),
        BrsOperations.Trim(passenger.SeatNumber, 8), isCorrection);
}

/// <summary>Which passenger of a flight a baggage message is about. One rule for departure and arrival.</summary>
public static class PassengerMatching
{
    /// <summary>
    /// The passenger of the message on the flight: the one it corrects (<see cref="CorrectedAsync"/>) or matches (<see cref="FindAsync"/>), updated with
    /// <paramref name="apply"/>, else the new one of <paramref name="create"/>, saved so that its id is set.
    /// <paramref name="tagOwners"/> are the passenger ids of the bags with a tag of the message.
    /// </summary>
    public static async Task<TPassenger> ResolveAsync<TPassenger>(IScannerDbContext db, DbSet<TPassenger> passengers, int flightId,
        MessagePassenger message, IQueryable<int> tagOwners, Func<TPassenger> create, Action<TPassenger> apply, CancellationToken ct)
        where TPassenger : class, IFlightPassenger
    {
        var onFlight = passengers.Where(p => p.FlightId == flightId);
        var found = await CorrectedAsync(onFlight, message, tagOwners, ct) ?? await FindAsync(onFlight, message, tagOwners, ct);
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
    /// A change message is a correction when the bags of its tags on the flight belong to one passenger, of the message's name,
    /// and no other passenger holds a number it carries. That passenger then takes the numbers. Otherwise null: the message is
    /// matched like any other, so no number moves and no two passengers become one.
    /// </summary>
    private static async Task<TPassenger?> CorrectedAsync<TPassenger>(IQueryable<TPassenger> passengers, MessagePassenger message,
        IQueryable<int> tagOwners, CancellationToken ct)
        where TPassenger : class, IFlightPassenger
    {
        var (name, security, sequence, _, isCorrection) = message;
        if (!isCorrection || (security is null && sequence is null))
            return null;

        var owners = await passengers.Where(p => tagOwners.Contains(p.Id)).Take(2).ToListAsync(ct);
        if (owners is not [var owner] || owner.PassengerName != name)
            return null;

        var ownerId = owner.Id;
        if (await passengers.AnyAsync(p => p.Id != ownerId
                && ((security != null && p.SecurityNumber == security) || (sequence != null && p.SequenceNumber == sequence)), ct))
            return null;

        owner.CorrectNumbers(security, sequence);
        return owner;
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
        var (name, security, sequence, _, _) = message;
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
