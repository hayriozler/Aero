using Aero.Scanner.Application.Flights;
using Aero.Scanner.Contracts.Consts;
using Aero.Scanner.Contracts.Requests;
using Aero.Scanner.Domain.Aggregates.Mappings;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Aero.Scanner.Api.Endpoints;

/// <summary>
/// The flight interface: how any AODB gives its flights to the Scanner, which does not depend on a particular one. A tenant
/// whose AODB is Aero Flight is fed by the adapter in Aero.Scanner.DataExchange instead (when its FLIGHT interface is enabled).
/// Status codes are translated through the Flight Status Maps; a delete removes a flight that has no passenger, bag or reconciliation data.
/// </summary>
public static class FlightInterfaceEndpoints
{
    public static IEndpointRouteBuilder MapFlightInterfaceEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/flight-interface")
            .RequireAuthorization(ScannerPolicies.AirportOperator);

        group.MapPost("/flights", Upsert).WithName("UpsertInterfaceFlights");
        group.MapDelete("/flights/{direction}/{remoteId}", Delete).WithName("DeleteInterfaceFlight");
        return app;
    }

    private static async Task<Results<NoContent, BadRequest<string>>> Upsert(
        IReadOnlyList<FlightInterfaceFlight> flights, IFlightSyncService sync, CancellationToken ct)
    {
        foreach (var f in flights)
        {
            if (f.Direction is not (FlightStatusMap.Arrival or FlightStatusMap.Departure))
                return TypedResults.BadRequest($"Direction of flight '{f.RemoteId}' must be Arrival or Departure.");
            if (string.IsNullOrWhiteSpace(f.RemoteId) || f.RemoteId.Length > 25)
                return TypedResults.BadRequest("RemoteId is required (25 characters at most).");
            if (string.IsNullOrWhiteSpace(f.AirlineCode) || string.IsNullOrWhiteSpace(f.FlightNumber))
                return TypedResults.BadRequest($"Flight '{f.RemoteId}' needs an airline code and a flight number.");
        }

        await sync.ApplyAsync(
            [.. flights.Select(f => new SyncedFlight(
                f.Direction, f.RemoteId.Trim(), f.AirlineCode.Trim(), f.FlightNumber.Trim(), f.Scheduled.UtcDateTime, f.Estimated?.UtcDateTime,
                f.OtherAirport, f.Status, f.Terminal, f.Registration, f.ParkingPosition, f.Belts, f.CountryType, f.StopAirport))],
            ct);
        return TypedResults.NoContent();
    }

    private static async Task<Results<NoContent, NotFound>> Delete(
        string direction, string remoteId, IFlightSyncService sync, CancellationToken ct) =>
        await sync.RemoveAsync(direction, remoteId, ct) ? TypedResults.NoContent() : TypedResults.NotFound();
}
