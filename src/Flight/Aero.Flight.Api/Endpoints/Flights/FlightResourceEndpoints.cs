using Aero.Flight.Application.OpsFlights.Resources;
using Aero.Flight.Contracts;
using Aero.Flight.Contracts.Requests.Flights;
using Aero.Flight.Contracts.Responses.Flights;
using Aero.Flight.Domain.Identity;
using Aero.Flight.Domain.Ops.Resources;
using Aero.Shared.Application;
using Aero.Shared.Application.Managers;
using Aero.Shared.WebUtilities;
using FluentValidation;

namespace Aero.Flight.Api.Endpoints.Flights;

public static class FlightResourceEndpoints
{
    private static readonly Dictionary<string, string> _defaultDurationConfigNames = new(StringComparer.OrdinalIgnoreCase)
    {
        // "gate" is a leg-agnostic fallback for ResourceTimeline.razor's unified gate browser,
        // which isn't tied to one flight/leg — mapped to the arrival figures. Leg-specific callers
        // (e.g. FlightEditPanel.razor) use "arrivalgate"/"departuregate" for the precise default.
        ["gate"] = "Resources.ArrivalGate.DefaultDurationMinutes",
        ["arrivalgate"] = "Resources.ArrivalGate.DefaultDurationMinutes",
        ["departuregate"] = "Resources.DepartureGate.DefaultDurationMinutes",
        ["arrivalbelt"] = "Resources.ArrivalBelt.DefaultDurationMinutes",
        ["departurebelt"] = "Resources.DepartureBelt.DefaultDurationMinutes",
        ["counter"] = "Resources.Counter.DefaultDurationMinutes",
        ["parkposition"] = "Resources.ParkPosition.DefaultDurationMinutes",
    };

    public static IEndpointRouteBuilder MapFlightResourceEndpoints(this IEndpointRouteBuilder app)
    {
        MapResourceEndpoints<OpsArrivalGate>(app, "/api/flights/arrivals/{flightId:long}/gates");
        MapResourceEndpoints<OpsArrivalBelt>(app, "/api/flights/arrivals/{flightId:long}/arrivalbelts");
        MapResourceEndpoints<OpsDepartureGate>(app, "/api/flights/departures/{flightId:long}/gates");
        MapResourceEndpoints<OpsDepartureBelt>(app, "/api/flights/departures/{flightId:long}/departurebelts");
        MapResourceEndpoints<OpsCounter>(app, "/api/flights/departures/{flightId:long}/counters");

        app.MapGet("/api/flights/resource-defaults/{kind}", async (
            string kind,
            IAeroConfigManager aeroConfig,
            HttpContext ctx,
            CancellationToken ct) =>
        {
            if (!_defaultDurationConfigNames.TryGetValue(kind, out var configName))
                return ApiResult.NotFound(ctx, "UNKNOWN_RESOURCE_KIND", $"Unknown resource kind '{kind}'.");

            var minutes = await aeroConfig.GetIntAsync(configName, ResourceDefaultsConstants.FallbackDurationMinutes, ct);
            return ApiResult.Ok(ctx, new ResourceDefaultsResponse(minutes));
        }).RequireAuthorization(FlightPermissions.FlightView);

        app.MapGet("/api/flights/status-colors", async (
            IAeroConfigManager aeroConfig,
            HttpContext ctx,
            CancellationToken ct) =>
        {
            var colors = await aeroConfig.GetByPrefixAsync("FlightStatus.Color.", ct);
            return ApiResult.Ok(ctx, colors);
        }).RequireAuthorization(FlightPermissions.FlightView);

        app.MapGet("/api/flights/resource-grid-date-format", async (
            IAeroConfigManager aeroConfig,
            HttpContext ctx,
            CancellationToken ct) =>
        {
            var format = await aeroConfig.GetAsync("Resources.Grid.DateFormat", ct);
            return ApiResult.Ok(ctx, new ResourceGridDateFormatResponse(format ?? "dd.MM"));
        }).RequireAuthorization(FlightPermissions.FlightView);

        return app;
    }

    private sealed record ResourceDefaultsResponse(int DurationMinutes);
    private sealed record ResourceGridDateFormatResponse(string DateFormat);

    private static void MapResourceEndpoints<TResource>(IEndpointRouteBuilder app, string basePath)
        where TResource : ResourceBase
    {
        app.MapGet(basePath, async (
            long flightId,
            IQueryHandler<ListFlightResourcesQuery<TResource>, IReadOnlyList<FlightResourceResponse>> handler,
            HttpContext ctx,
            CancellationToken ct) =>
            ApiResult.Ok(ctx, await handler.HandleAsync(new ListFlightResourcesQuery<TResource>(flightId), ct)))
            .RequireAuthorization(FlightPermissions.FlightView);

        app.MapPost(basePath, async (
            long flightId,
            FlightResourceRequest request,
            ICommandHandler<AddFlightResourceCommand<TResource>, FlightResourceResponse> handler,
            IValidator<FlightResourceRequest> validator,
            HttpContext ctx,
            CancellationToken ct) =>
        {
            var validation = await validator.ValidateAsync(request, ct);
            if (!validation.IsValid)
                return ApiResult.ValidationFailed(ctx, validation);

            var result = await handler.HandleAsync(new AddFlightResourceCommand<TResource>(flightId, request), ct);
            return ApiResult.Created(ctx, result, $"{basePath}/{result.Id}");
        }).RequireAuthorization(FlightPermissions.FlightCreate);

        app.MapPut($"{basePath}/{{resourceId:long}}", async (
            long flightId,
            long resourceId,
            FlightResourceRequest request,
            ICommandHandler<UpdateFlightResourceCommand<TResource>, FlightResourceResponse?> handler,
            IValidator<FlightResourceRequest> validator,
            HttpContext ctx,
            CancellationToken ct) =>
        {
            var validation = await validator.ValidateAsync(request, ct);
            if (!validation.IsValid)
                return ApiResult.ValidationFailed(ctx, validation);

            var result = await handler.HandleAsync(new UpdateFlightResourceCommand<TResource>(flightId, resourceId, request), ct);
            return result is null
                ? ApiResult.NotFound(ctx, "RESOURCE_NOT_FOUND", $"Resource {resourceId} not found.")
                : ApiResult.Ok(ctx, result);
        }).RequireAuthorization(FlightPermissions.FlightUpdate);

        app.MapDelete($"{basePath}/{{resourceId:long}}", async (
            long flightId,
            long resourceId,
            ICommandHandler<DeleteFlightResourceCommand<TResource>, bool> handler,
            HttpContext ctx,
            CancellationToken ct) =>
        {
            var deleted = await handler.HandleAsync(new DeleteFlightResourceCommand<TResource>(flightId, resourceId), ct);
            return deleted
                ? ApiResult.NoContent(ctx)
                : ApiResult.NotFound(ctx, "RESOURCE_NOT_FOUND", $"Resource {resourceId} not found.");
        }).RequireAuthorization(FlightPermissions.FlightDelete);

        app.MapPut($"{basePath}/payer", async (
            long flightId,
            BulkResourcePayerRequest request,
            ICommandHandler<BulkUpdateResourcePayerCommand<TResource>, IReadOnlyList<FlightResourceResponse>> handler,
            IValidator<BulkResourcePayerRequest> validator,
            HttpContext ctx,
            CancellationToken ct) =>
        {
            var validation = await validator.ValidateAsync(request, ct);
            if (!validation.IsValid)
                return ApiResult.ValidationFailed(ctx, validation);

            var result = await handler.HandleAsync(new BulkUpdateResourcePayerCommand<TResource>(flightId, request.PayerCompanyCode), ct);
            return ApiResult.Ok(ctx, result);
        }).RequireAuthorization(FlightPermissions.FlightUpdate);

        app.MapPut($"{basePath}/status", async (
            long flightId,
            BulkResourceStatusRequest request,
            ICommandHandler<BulkUpdateResourceStatusCommand<TResource>, IReadOnlyList<FlightResourceResponse>> handler,
            IValidator<BulkResourceStatusRequest> validator,
            HttpContext ctx,
            CancellationToken ct) =>
        {
            var validation = await validator.ValidateAsync(request, ct);
            if (!validation.IsValid)
                return ApiResult.ValidationFailed(ctx, validation);

            var result = await handler.HandleAsync(new BulkUpdateResourceStatusCommand<TResource>(flightId, request.StatusCode), ct);
            return ApiResult.Ok(ctx, result);
        }).RequireAuthorization(FlightPermissions.FlightUpdate);
    }
}
