namespace Aero.Shared.Domain;

public static class TenantInterfaceSettingConst
{
    public const string FidsInterfaceCodeKey = "FIDS";
    public const string ScannerInterfaceCodeKey = "SCANNER";
    public const string TextParserInterfaceCodeKey = "TEXTPARSER";
    public const string FlightInterfaceCodeKey = "FLIGHT";
    public const string FidsConnectionStringKey = "FIDS.ConnectionString";
    public const string ScannerConnectionStringKey = "SCANNER.ConnectionString";
    public const string TextParserConnectionStringKey = "TEXTPARSER.ConnectionString";
    public const string FlightConnectionStringKey = "FLIGHT.ConnectionString";
    public const string FlightConnectionStringSuffix = "AERO_FLIGHT";
    public const string FidsConnectionStringSuffix = "AERO_FIDS";
    public const string TextParserConnectionStringSuffix = "AERO_TEXTPARSER";
    public const string ScannerConnectionStringSuffix = "AERO_SCANNER";

    public const string FlightHomeAirportKey = "FLIGHT.HomeAirport";
    public const string TextParserHomeAirportKey = "TEXTPARSER.HomeAirport";

    // The tenant's time zone (an IANA id from the tenant catalog's Timezone table), for each system that shows local
    // time. Each system's migrations copy it into its own settings: Flight's Display.TimeZone, FIDS's Display.TimeZone.
    public const string FlightTimeZoneKey = "FLIGHT.TimeZone";
    public const string FidsTimeZoneKey = "FIDS.TimeZone";
    // Read by the Scanner as it is (not copied): the local date of a flight is its date in this zone. Without it, FLIGHT.TimeZone.
    public const string ScannerTimeZoneKey = "SCANNER.TimeZone";
}
