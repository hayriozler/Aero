using Aero.Shared.Contracts.Tenancy;
using Aero.Shared.Domain;

namespace Aero.Scanner.DataExchange.AeroFlightSource;

/// <summary>
/// The Scanner does not depend on Aero Flight: any AODB can feed it through the flight interface endpoints
/// (<c>/api/flight-interface</c>). This folder is the adapter for tenants whose AODB is Aero Flight. It only runs for a tenant that has
/// the FLIGHT interface enabled in the TenantInterface table, and does nothing at all when no tenant has.
/// </summary>
internal static class AeroFlightSourceOptions
{
    // How far from today a flight is kept in the Scanner (days either side).
    public const int WindowDays = 2;

    // These mirror Aero.Flight.Contracts.Topology; the Scanner does not reference that project.
    public const string Exchange = "aeroflight.flights";
    public const string Queue = "aeroscanner.flight-updates";
    public const string TenantHeader = "tenant";
    public const string ArrivalDeleted = "flight.arrival.deleted";
    public const string DepartureDeleted = "flight.departure.deleted";

    public static bool IsEnabledFor(TenantInfo tenant) =>
        tenant.TenantInterfaces?.Any(i => string.Equals(i.InterfaceCode, TenantInterfaceSettingConst.FlightInterfaceCodeKey, StringComparison.OrdinalIgnoreCase)) == true;
}
