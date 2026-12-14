namespace Aero.Flight.Contracts.Metadatas;

public sealed record HandlingUnit(string Code, string Name);

// The units a ground handling service can be measured in. The web combo box and the API validation
// both read this list, so add or remove a unit here only. A code has at most 15 characters.
public static class HandlingUnits
{
    public static IReadOnlyList<HandlingUnit> All { get; } =
    [
        // Count
        new("EA", "Each"),
        new("PCS", "Pieces"),
        new("BAG", "Bags"),
        new("PAX", "Passengers"),
        new("FLT", "Per flight"),
        new("TRN", "Per turnaround"),
        new("MVT", "Per movement"),
        new("SVC", "Per service"),
        new("TRIP", "Trips"),
        new("ULD", "Unit load devices"),
        new("PLT", "Pallets"),
        new("CART", "Carts"),
        // Time
        new("MIN", "Minutes"),
        new("HR", "Hours"),
        new("DAY", "Days"),
        // Weight
        new("KG", "Kilograms"),
        new("T", "Tonnes"),
        new("LB", "Pounds"),
        // Volume
        new("L", "Litres"),
        new("USG", "US gallons"),
        new("M3", "Cubic metres"),
        // Distance and area
        new("M", "Metres"),
        new("KM", "Kilometres"),
        new("M2", "Square metres"),
        // Energy
        new("KWH", "Kilowatt hours"),
    ];

    public static bool IsKnown(string? code) =>
        All.Any(u => string.Equals(u.Code, code, StringComparison.OrdinalIgnoreCase));
}
