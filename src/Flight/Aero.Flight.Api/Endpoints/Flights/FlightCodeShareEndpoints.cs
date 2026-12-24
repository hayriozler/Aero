using Aero.Flight.Application.OpsFlights.CodeShares;
using Aero.Flight.Contracts.Requests.Flights;
using Aero.Flight.Contracts.Responses.Flights;
using Aero.Flight.Domain.Identity;
using Aero.Flight.Domain.Ops.Resources;
using Aero.Shared.Application;
using Aero.Shared.WebUtilities;
using FluentValidation;

namespace Aero.Flight.Api.Endpoints.Flights;

public static class FlightCodeShareEndpoints
{
    public static IEndpointRouteBuilder MapFlightCodeShareEndpoints(this IEndpointRouteBuilder app)
    {
        MapCodeShareEndpoints<OpsArrivalCodeShare>(app, "/api/flights/arrivals/{flightId:long}/codeshares");
        MapCodeShareEndpoints<OpsDepartureCodeShare>(app, "/api/flights/departures/{flightId:long}/codeshares");

        return app;
    }

    private static void MapCodeShareEndpoints<TCodeShare>(IEndpointRouteBuilder app, string basePath)
        where TCodeShare : OpsCodeShare
    {
        app.MapGet(basePath, async (
            long flightId,
            IQueryHandler<ListCodeSharesQuery<TCodeShare>, IReadOnlyList<CodeShareResponse>> handler,
            HttpContext ctx,
            CancellationToken ct) =>
            ApiResult.Ok(ctx, await handler.HandleAsync(new ListCodeSharesQuery<TCodeShare>(flightId), ct)))
            .RequireAuthorization(FlightPermissions.FlightView);

        app.MapPost(basePath, async (
            long flightId,
            CodeShareRequest request,
            ICommandHandler<AddCodeShareCommand<TCodeShare>, CodeShareResponse> handler,
            IValidator<CodeShareRequest> validator,
            HttpContext ctx,
            CancellationToken ct) =>
        {
            var validation = await validator.ValidateAsync(request, ct);
            if (!validation.IsValid)
                return ApiResult.ValidationFailed(ctx, validation);

            var result = await handler.HandleAsync(new AddCodeShareCommand<TCodeShare>(flightId, request), ct);
            return ApiResult.Created(ctx, result, $"{basePath}/{result.Id}");
        }).RequireAuthorization(FlightPermissions.FlightCreate);

        app.MapPut($"{basePath}/{{codeShareId:long}}", async (
            long flightId,
            long codeShareId,
            CodeShareRequest request,
            ICommandHandler<UpdateCodeShareCommand<TCodeShare>, CodeShareResponse?> handler,
            IValidator<CodeShareRequest> validator,
            HttpContext ctx,
            CancellationToken ct) =>
        {
            var validation = await validator.ValidateAsync(request, ct);
            if (!validation.IsValid)
                return ApiResult.ValidationFailed(ctx, validation);

            var result = await handler.HandleAsync(new UpdateCodeShareCommand<TCodeShare>(flightId, codeShareId, request), ct);
            return result is null
                ? ApiResult.NotFound(ctx, "CODESHARE_NOT_FOUND", $"Codeshare {codeShareId} not found.")
                : ApiResult.Ok(ctx, result);
        }).RequireAuthorization(FlightPermissions.FlightUpdate);

        app.MapDelete($"{basePath}/{{codeShareId:long}}", async (
            long flightId,
            long codeShareId,
            ICommandHandler<DeleteCodeShareCommand<TCodeShare>, bool> handler,
            HttpContext ctx,
            CancellationToken ct) =>
        {
            var deleted = await handler.HandleAsync(new DeleteCodeShareCommand<TCodeShare>(flightId, codeShareId), ct);
            return deleted
                ? ApiResult.NoContent(ctx)
                : ApiResult.NotFound(ctx, "CODESHARE_NOT_FOUND", $"Codeshare {codeShareId} not found.");
        }).RequireAuthorization(FlightPermissions.FlightDelete);
    }
}
