using Aero.TextMessageParser.Application.Dtos;
using Aero.TextMessageParser.Application.Persistence;
using Aero.TextMessageParser.Domain;
using Microsoft.EntityFrameworkCore;

namespace Aero.TextMessageParser.Application.Services;

/// <summary>
/// Turns a parsed BCM into flight state: one <see cref="ParsedDepartureFlight"/> per airline + number + full date + airport (created or
/// updated by FOM and FCM) and one <see cref="DepartureFlightEvent"/> per message as history. Nothing is saved here; the processor saves
/// everything with the text message status in one transaction and the unique index on the flight is the final guard.
/// </summary>
/// <remarks>
/// Order and repeats work as for bags: the flight remembers the message time and .V part number of the last message applied, and
/// an older FOM or FCM is only written to the history (Applied = false). A repeated FOM on an open flight leaves the state as it
/// is. A DBM (delete baggage) changes no flight state; it is history only, linked to the flight when it is known.
/// </remarks>
public sealed class ParsedFlightWriter(ITextMessageParserDbContext db)
{
    public async Task ApplyAsync(TextMessage message, BcmDto bcm, CancellationToken cancellationToken)
    {
        var type = message.Header.SecondaryIdentifier?.ToUpperInvariant() ?? bcm.SubType.ToUpperInvariant();
        var at = message.ReceivedAtUtc;
        var part = int.TryParse(bcm.PartNumber, out var p) ? p : 0;
        var airline = bcm.AirlineCode;
        var number = bcm.FlightNumber;
        var date = bcm.FlightIataDate;
        var day = FlightDateResolver.Resolve(date, at);
        var airport = bcm.SourceAirportCode;
        var destination = bcm.Destination;

        var state = type switch
        {
            Consts.FOM => FlightState.Open,
            Consts.FCM => FlightState.Closed,
            _ => null
        };

        var flight = await FindAsync(airline, number, date, day, airport, cancellationToken);
        var applied = true;
        if (state is not null)
        {
            if (flight is null)
            {
                flight = ParsedDepartureFlight.Create(airline, number, date, day, airport, message.Id, at, part);
                flight.Apply(state, at, part, message.Id);
                db.ParsedDepartureFlights.Add(flight);
            }
            else if (flight.IsNewerOrSame(at, part, message.Id))
                flight.Apply(state, at, part, message.Id);
            else
                applied = false;

            // A destination is a fact of the message, not state: it is recorded even when the message is out of order, and
            // a known destination is never added twice or moved.
            flight.AddDestination(destination, message.Id);
        }

        db.DepartureFlightEvents.Add(DepartureFlightEvent.Create(message.Id, type, flight, at, part, applied, bcm.AckRequest, bcm.SourceIndicator,
            airline, number, date, day, airport, destination));
    }

    private async Task<ParsedDepartureFlight?> FindAsync(string airline, string number, string date, DateOnly? day, string airport, CancellationToken cancellationToken) =>
        db.ParsedDepartureFlights.Local.FirstOrDefault(f => f.AirlineCode == airline && f.FlightNumber == number && f.FlightDay == day && f.FlightDate == date && f.Airport == airport)
        ?? await db.ParsedDepartureFlights.Include(f => f.Destinations).FirstOrDefaultAsync(
            f => f.AirlineCode == airline && f.FlightNumber == number && f.FlightDay == day && f.FlightDate == date && f.Airport == airport, cancellationToken);
}
