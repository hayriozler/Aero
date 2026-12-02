using Aero.Shared.WebUtilities;
using Aero.Flight.Api.Infrastructure;
using Aero.Flight.Application.OpsFlights.Services;
using Aero.Flight.Domain.Identity;
using Aero.Flight.Domain.Ops.Services;
using FluentValidation;
using Aero.Flight.Contracts.Requests.Flights;
using Aero.Flight.Contracts.Responses.Flights;
using Aero.Shared.Application;

namespace Aero.Flight.Api.Endpoints.Flights;

public static class FlightServiceEndpoints
{
    public static IEndpointRouteBuilder MapFlightServiceEndpoints(this IEndpointRouteBuilder app)
    {
        MapServiceEndpoints<OpsArrivalService>(app, "/api/flights/arrivals/{flightId:long}/services");
        MapServiceEndpoints<OpsDepartureService>(app, "/api/flights/departures/{flightId:long}/services");

        return app;
    }

    private static void MapServiceEndpoints<TService>(IEndpointRouteBuilder app, string basePath)
        where TService : OpsService
    {
        app.MapGet(basePath, async (
            long flightId,
            IQueryHandler<ListServicesQuery<TService>, IReadOnlyList<FlightServiceResponse>> handler,
            HttpContext ctx,
            CancellationToken ct) =>
            ApiResult.Ok(ctx, await handler.HandleAsync(new ListServicesQuery<TService>(flightId), ct)))
            .RequireAuthorization(FlightPermissions.FlightView);

        app.MapPost(basePath, async (
            long flightId,
            FlightServiceRequest request,
            ICommandHandler<AddServiceCommand<TService>, FlightServiceResponse> handler,
            IValidator<FlightServiceRequest> validator,
            HttpContext ctx,
            CancellationToken ct) =>
        {
            var validation = await validator.ValidateAsync(request, ct);
            if (!validation.IsValid)
                return ApiResult.ValidationFailed(ctx, validation);

            var result = await handler.HandleAsync(new AddServiceCommand<TService>(flightId, request), ct);
            return ApiResult.Created(ctx, result, $"{basePath}/{result.Id}");
        }).RequireAuthorization(FlightPermissions.FlightWrite);

        app.MapPut($"{basePath}/{{serviceId:long}}", async (
            long flightId,
            long serviceId,
            FlightServiceRequest request,
            ICommandHandler<UpdateServiceCommand<TService>, FlightServiceResponse?> handler,
            IValidator<FlightServiceRequest> validator,
            HttpContext ctx,
            CancellationToken ct) =>
        {
            var validation = await validator.ValidateAsync(request, ct);
            if (!validation.IsValid)
                return ApiResult.ValidationFailed(ctx, validation);

            var result = await handler.HandleAsync(new UpdateServiceCommand<TService>(flightId, serviceId, request), ct);
            return result is null
                ? ApiResult.NotFound(ctx, "SERVICE_NOT_FOUND", $"Service {serviceId} not found.")
                : ApiResult.Ok(ctx, result);
        }).RequireAuthorization(FlightPermissions.FlightWrite);

        app.MapDelete($"{basePath}/{{serviceId:long}}", async (
            long flightId,
            long serviceId,
            ICommandHandler<DeleteServiceCommand<TService>, bool> handler,
            HttpContext ctx,
            CancellationToken ct) =>
        {
            var deleted = await handler.HandleAsync(new DeleteServiceCommand<TService>(flightId, serviceId), ct);
            return deleted
                ? ApiResult.NoContent(ctx)
                : ApiResult.NotFound(ctx, "SERVICE_NOT_FOUND", $"Service {serviceId} not found.");
        }).RequireAuthorization(FlightPermissions.FlightWrite);
    }
}
