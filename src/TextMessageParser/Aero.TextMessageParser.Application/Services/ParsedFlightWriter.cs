using Aero.TextMessageParser.Application.Dtos;
using Aero.TextMessageParser.Application.Persistence;
using Aero.TextMessageParser.Domain;
using Microsoft.EntityFrameworkCore;

namespace Aero.TextMessageParser.Application.Services;

/// <summary>
/// Turns a parsed BCM (FOM, FCM or DBM) into one <see cref="DepartureFlightEvent"/>. Nothing is saved here; the processor saves
/// everything with the text message status in one transaction.
/// </summary>
/// <remarks>
/// A flight has a next and a final destination and a message names one at most. Each event therefore carries the destinations of
/// the flight's last FOM or FCM (airline, number, date and airport), and a FOM or FCM adds its own. At most two are kept: the first
/// named is the next destination and the last named the final one. A DBM adds none.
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

        var previous = await db.DepartureFlightEvents.AsNoTracking()
            .Where(e => e.AirlineCode == airline && e.FlightNumber == number && e.FlightDay == day && e.FlightDate == date
                && e.Airport == airport && (e.MessageType == Consts.FOM || e.MessageType == Consts.FCM))
            .OrderByDescending(e => e.Id)
            .FirstOrDefaultAsync(cancellationToken);

        List<string> destinations = [.. previous?.Destinations ?? []];
        var named = bcm.Destination?.Trim().ToUpperInvariant();
        if (type is Consts.FOM or Consts.FCM && !string.IsNullOrEmpty(named) && !destinations.Contains(named))
            destinations.Add(named);
        if (destinations.Count > 2)
            destinations = [destinations[0], destinations[^1]];

        db.DepartureFlightEvents.Add(DepartureFlightEvent.Create(message.Id, type, at, part, bcm.AckRequest, bcm.SourceIndicator,
            airline, number, date, day, airport, bcm.Destination, destinations));
    }
}
