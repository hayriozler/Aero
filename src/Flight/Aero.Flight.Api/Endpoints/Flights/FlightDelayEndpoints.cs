using Aero.Flight.Application.OpsFlights.Delays;
using Aero.Flight.Contracts.Requests.Flights;
using Aero.Flight.Contracts.Responses.Flights;
using Aero.Flight.Domain.Identity;
using Aero.Flight.Domain.Metadatas;
using Aero.Flight.Domain.Ops.Delays;
using Aero.Shared.Application;
using Aero.Shared.WebUtilities;
using FluentValidation;

namespace Aero.Flight.Api.Endpoints.Flights;

public static class FlightDelayEndpoints
{
    public static IEndpointRouteBuilder MapFlightDelayEndpoints(this IEndpointRouteBuilder app)
    {
        MapDelayEndpoints<OpsArrivalDelay>(app, "/api/flights/arrivals/{flightId:long}/delays");
        MapDelayEndpoints<OpsDepartureDelay>(app, "/api/flights/departures/{flightId:long}/delays");

        return app;
    }

    private static void MapDelayEndpoints<TDelay>(IEndpointRouteBuilder app, string basePath)
        where TDelay : Delay
    {
        app.MapGet(basePath, async (
            long flightId,
            IQueryHandler<ListDelaysQuery<TDelay>, IReadOnlyList<DelayResponse>> handler,
            HttpContext ctx,
            CancellationToken ct) =>
            ApiResult.Ok(ctx, await handler.HandleAsync(new ListDelaysQuery<TDelay>(flightId), ct)))
            .RequireAuthorization(FlightPermissions.FlightView);

        app.MapPost(basePath, async (
            long flightId,
            DelayRequest request,
            ICommandHandler<AddDelayCommand<TDelay>, DelayResponse> handler,
            IValidator<DelayRequest> validator,
            HttpContext ctx,
            CancellationToken ct) =>
        {
            var validation = await validator.ValidateAsync(request, ct);
            if (!validation.IsValid)
                return ApiResult.ValidationFailed(ctx, validation);

            var result = await handler.HandleAsync(new AddDelayCommand<TDelay>(flightId, request), ct);
            return ApiResult.Created(ctx, result, $"{basePath}/{result.Id}");
        }).RequireAuthorization(FlightPermissions.FlightCreate);

        app.MapPut($"{basePath}/{{delayId:long}}", async (
            long flightId,
            long delayId,
            DelayRequest request,
            ICommandHandler<UpdateDelayCommand<TDelay>, DelayResponse?> handler,
            IValidator<DelayRequest> validator,
            HttpContext ctx,
            CancellationToken ct) =>
        {
            var validation = await validator.ValidateAsync(request, ct);
            if (!validation.IsValid)
                return ApiResult.ValidationFailed(ctx, validation);

            var result = await handler.HandleAsync(new UpdateDelayCommand<TDelay>(flightId, delayId, request), ct);
            return result is null
                ? ApiResult.NotFound(ctx, "DELAY_NOT_FOUND", $"Delay {delayId} not found.")
                : ApiResult.Ok(ctx, result);
        }).RequireAuthorization(FlightPermissions.FlightUpdate);

        app.MapDelete($"{basePath}/{{delayId:long}}", async (
            long flightId,
            long delayId,
            ICommandHandler<DeleteDelayCommand<TDelay>, bool> handler,
            HttpContext ctx,
            CancellationToken ct) =>
        {
            var deleted = await handler.HandleAsync(new DeleteDelayCommand<TDelay>(flightId, delayId), ct);
            return deleted
                ? ApiResult.NoContent(ctx)
                : ApiResult.NotFound(ctx, "DELAY_NOT_FOUND", $"Delay {delayId} not found.");
        }).RequireAuthorization(FlightPermissions.FlightDelete);
    }
}
