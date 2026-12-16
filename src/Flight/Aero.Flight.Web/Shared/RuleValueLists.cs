namespace Aero.Flight.Web.Shared;

/// <summary>Which lookup lists (MetadataCatalog keys) hold the values of a rule field, and when a rule picks from them.</summary>
public static class RuleValueLists
{
    public const string HandlingServices = "handlingservices";

    public static IReadOnlyList<string> For(string field, IReadOnlyCollection<string> triggers) => field switch
    {
        "AirlineCode" or "OperatingAirlineCode" => ["airlines"],
        "DestinationAirportCode" or "OriginAirportCode" or "DivertAirportCode" => ["airports"],
        "FlightTypeCode" => ["flighttypes"],
        "AircraftCode" => ["aircraft"],
        "AircraftTypeCode" => ["aircrafttypes"],
        "TerminalCode" => ["terminals"],
        "CountryType" => ["country-types"],
        "Gates" => ["gates"],
        "Counters" => ["counters"],
        "Belts" => BeltsFor(triggers),
        "ParkPositionCode" or "CurrentParkPositionCode" => ["parkpositions"],
        "HandlingAgentCode" or "GatePayerCode" or "CounterPayerCode" or "BeltPayerCode"
            or "ParkPositionPayerCode" or "ServicePayerCode" => ["companies"],
        _ => []
    };

    // A part of a code (Starts With, Contains) and an ordering (Greater, Less) are typed, not picked. The resource
    // fields hold every code of the flight as one text, so there Contains asks for one whole code.
    public static bool Picks(string field, string @operator) =>
        @operator is "Equals" or "NotEquals" or "In"
        || (@operator == "Contains" && field is "Gates" or "Counters" or "Belts");

    private static List<string> BeltsFor(IReadOnlyCollection<string> triggers)
    {
        var departure = triggers.Any(t => !t.StartsWith("Arrival", StringComparison.Ordinal));
        var arrival = triggers.Any(t => !t.StartsWith("Departure", StringComparison.Ordinal));
        List<string> lists = [];
        if (departure || !arrival)
            lists.Add("departurebelts");
        if (arrival || !departure)
            lists.Add("arrivalbelts");
        return lists;
    }
}
