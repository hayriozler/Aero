namespace Aero.Scanner.Contracts.Requests.TextMessages;

public sealed record TextMessageDepartureBagDeleteRequest(long MessageId,
            char? AckRequest,
            char SourceIndicator, string SourceAirport,
            string AirlineCode, string FlightNumber, string FlightIataDate, string Destination,
            List<string> BagTags);
