namespace Aero.Flight.Domain.Metadatas;

// Well-known FlightStatus codes referenced directly in code (cancellation, the default/seed
// status, the "has this flight already left the gate" check and the final invoiced status).
// Everything else about a flight's status is free-form, sourced from the FlightStatus table itself.
// A test checks that every code here is in flight_status.csv.
public static class FlightStatusCodes
{
    public const string Scheduled = "SKD";
    public const string Cancelled = "CNL";
    public const string Invoiced = "INV";
    public const string OffBlock = "OFB";
    public const string Airborne = "AIR";
}
