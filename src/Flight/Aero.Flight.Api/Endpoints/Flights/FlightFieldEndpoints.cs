using Aero.Shared.WebUtilities;
using Aero.Flight.Api.Infrastructure;
using Aero.Flight.Application.OpsFlights.Commands;
using Aero.Flight.Domain.Identity;
using Aero.Flight.Domain.Ops;
using Aero.Flight.Contracts.Requests.Flights;
using Aero.Shared.Application;

namespace Aero.Flight.Api.Endpoints.Flights;


public static class FlightFieldEndpoints
{
    public static IEndpointRouteBuilder MapFlightFieldEndpoints(this IEndpointRouteBuilder app)
    {
        MapFieldEndpoints<ArrivalFlight>(app, "/api/flights/arrivals/{flightId:long}");
        MapFieldEndpoints<DepartureFlight>(app, "/api/flights/departures/{flightId:long}");

        return app;
    }

    private static void MapFieldEndpoints<TFlight>(IEndpointRouteBuilder app, string basePath)
        where TFlight : OpsFlight
    {
        app.MapPut($"{basePath}/status", async (
            long flightId,
            UpdateFlightStatusRequest request,
            ICommandHandler<UpdateFlightStatusCommand<TFlight>, bool> handler,
            HttpContext ctx,
            CancellationToken ct) =>
        {
            var updated = await handler.HandleAsync(new UpdateFlightStatusCommand<TFlight>(flightId, request.StatusCode), ct);
            return updated
                ? ApiResult.Ok(ctx, true)
                : ApiResult.NotFound(ctx, "FLIGHT_NOT_FOUND", $"Flight {flightId} not found.");
        }).RequireAuthorization(FlightPermissions.FlightWrite);

        app.MapPut($"{basePath}/terminal", async (
            long flightId,
            UpdateFlightTerminalRequest request,
            ICommandHandler<UpdateFlightTerminalCommand<TFlight>, bool> handler,
            HttpContext ctx,
            CancellationToken ct) =>
        {
            var updated = await handler.HandleAsync(new UpdateFlightTerminalCommand<TFlight>(flightId, request.TerminalCode), ct);
            return updated
                ? ApiResult.Ok(ctx, true)
                : ApiResult.NotFound(ctx, "FLIGHT_NOT_FOUND", $"Flight {flightId} not found.");
        }).RequireAuthorization(FlightPermissions.FlightWrite);

        app.MapPut($"{basePath}/registration", async (
            long flightId,
            UpdateFlightRegistrationRequest request,
            ICommandHandler<UpdateFlightRegistrationCommand<TFlight>, bool> handler,
            HttpContext ctx,
            CancellationToken ct) =>
        {
            var updated = await handler.HandleAsync(new UpdateFlightRegistrationCommand<TFlight>(flightId, request.AircraftCode), ct);
            return updated
                ? ApiResult.Ok(ctx, true)
                : ApiResult.NotFound(ctx, "FLIGHT_NOT_FOUND", $"Flight {flightId} not found.");
        }).RequireAuthorization(FlightPermissions.FlightWrite);
    }
}
