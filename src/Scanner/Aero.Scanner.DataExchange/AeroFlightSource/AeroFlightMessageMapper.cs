using System.Text.Json;
using Aero.Scanner.Application.Flights;
using Aero.Scanner.Domain.Aggregates.Mappings;

namespace Aero.Scanner.DataExchange.AeroFlightSource;

// Reads the JSON of a flight update published by Aero Flight (flight.arrival.updated and the like).
internal static class AeroFlightMessageMapper
{
    public static SyncedFlight? Map(JsonElement root)
    {
        if (!root.TryGetProperty("flightType", out var typeElement) || typeElement.GetString() is not { } direction
            || (direction != FlightStatusMap.Arrival && direction != FlightStatusMap.Departure))
            return null;
        if (!root.TryGetProperty("flight", out var flight) || flight.ValueKind != JsonValueKind.Object)
            return null;

        var arrival = direction == FlightStatusMap.Arrival;
        var id = Text(flight, "id");
        // The BRS works with IATA codes, as baggage messages and handling contracts do. "airlineCode" is Aero Flight's own key.
        var airline = Text(flight, "airlineIataCode") is { Length: > 0 } iata ? iata : Text(flight, "airlineCode");
        var number = Text(flight, "flightNumber");
        var scheduled = Time(flight, arrival ? "sta" : "std");
        if (id is null || airline is null || number is null || scheduled is null)
            return null;

        return new SyncedFlight(
            direction, id, airline, number, scheduled.Value.UtcDateTime, Time(flight, arrival ? "eta" : "etd")?.UtcDateTime,
            Text(flight, arrival ? "originAirportCode" : "destinationAirportCode"),
            Text(flight, "status"), Text(flight, "terminalCode"), Text(flight, "aircraftCode"),
            Codes(root, "parkPositionsResources"), Codes(root, "beltsResources"), Text(flight, "countryType"),
            Text(flight, arrival ? "previousAirportCode" : "nextAirportCode"));
    }

    public static (string Direction, string Id)? MapDeleted(JsonElement root)
    {
        if (!root.TryGetProperty("flightType", out var typeElement) || typeElement.GetString() is not { } direction)
            return null;
        return root.TryGetProperty("flight", out var flight) && Text(flight, "id") is { } id ? (direction, id) : null;
    }

    // The codes of a resource list, without the ones being deleted; null when the message carries no such list.
    private static string? Codes(JsonElement root, string listName)
    {
        if (!root.TryGetProperty(listName, out var list) || list.ValueKind != JsonValueKind.Array)
            return null;

        var codes = new List<string>();
        foreach (var item in list.EnumerateArray())
        {
            if (item.TryGetProperty("operation", out var operation) && operation.GetString() == "deleted")
                continue;
            if (item.TryGetProperty("resource", out var resource) && Text(resource, "code") is { Length: > 0 } code)
                codes.Add(code);
        }

        return string.Join(',', codes);
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null
            ? value.ValueKind == JsonValueKind.String ? value.GetString() : value.ToString()
            : null;

    private static DateTimeOffset? Time(JsonElement element, string name) =>
        Text(element, name) is { } text && DateTimeOffset.TryParse(text, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var time)
            ? time : null;
}
