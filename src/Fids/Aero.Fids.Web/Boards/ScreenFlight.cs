using Aero.Fids.Domain.Flights;

namespace Aero.Fids.Web.Boards;

// A flight as list screens receive it: only the fields screens show. Empty fields are left out of the JSON
// (see AddJsonProtocol in Program.cs), so a flight without an estimate or names sends less still.
internal sealed record ScreenFlight(
    long FlightId,
    string FlightType,
    IReadOnlyList<FidsFlightDesignator> Designators,
    string Status,
    DateTimeOffset ScheduledTime,
    string ScheduledTimeLocal,
    DateTimeOffset? EstimatedTime,
    string? EstimatedTimeLocal,
    string? TerminalCode,
    string RouteAirportCode,
    string? RouteAirportName,
    string? RouteCountryName,
    string? AirlineName,
    IReadOnlyList<ScreenResource> Resources,
    FlightRemark? Remark);

internal sealed record ScreenResource(string Kind, string Code, string? Status);

internal static class ScreenFlights
{
    public static ScreenFlight From(FidsFlight f) => new(
        f.FlightId, f.FlightType, f.Designators, f.Status, f.ScheduledTime, f.ScheduledTimeLocal, f.EstimatedTime, f.EstimatedTimeLocal,
        f.TerminalCode, f.RouteAirportCode, f.RouteAirportName, f.RouteCountryName, f.AirlineName,
        [.. f.Resources.Select(r => new ScreenResource(r.Kind, r.Code, r.Status))],
        FlightRemarks.ForList(f));

    public static IReadOnlyList<ScreenFlight> From(IReadOnlyList<FidsFlight> flights) => [.. flights.Select(From)];
}
