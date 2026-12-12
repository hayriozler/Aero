using Aero.TextMessageParser.Application.Persistence;
using Aero.TextMessageParser.Domain;
using Microsoft.EntityFrameworkCore;

namespace Aero.TextMessageParser.Application.Services;

/// <summary>Finds or creates the <see cref="ParsedPassenger"/> of a bag message, for the departure and the arrival writer alike.</summary>
internal static class PassengerUpsert
{
    public static async Task<ParsedPassenger> UpsertAsync(ITextMessageParserDbContext db, string? pnrAddress, string name, string airline,
        string flightNumber, string flightDate, DateOnly? flightDay, char? status, string? sequenceNumber, string? securityNumber, char? passengerClass,
        char? profileStatus, string? seatNumber, CancellationToken cancellationToken)
    {
        var key = ParsedPassenger.BuildKey(pnrAddress, name, airline, flightNumber, flightDate, flightDay);
        var passenger = db.ParsedPassengers.Local.FirstOrDefault(p => p.PassengerKey == key)
            ?? await db.ParsedPassengers.FirstOrDefaultAsync(p => p.PassengerKey == key, cancellationToken);
        if (passenger is null)
        {
            passenger = ParsedPassenger.Create(key, name, pnrAddress, airline, flightNumber, flightDate, flightDay);
            db.ParsedPassengers.Add(passenger);
        }
        passenger.Apply(status, sequenceNumber, securityNumber, passengerClass, profileStatus, seatNumber);
        return passenger;
    }
}
