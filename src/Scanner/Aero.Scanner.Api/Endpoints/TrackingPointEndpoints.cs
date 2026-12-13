using Aero.Scanner.Application.Interfaces;
using Aero.Scanner.Contracts.Consts;
using Aero.Scanner.Contracts.Dtos;
using Aero.Scanner.Contracts.Requests;
using Aero.Scanner.Domain.Aggregates.Tracking;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.WebUtilities.Validations;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Aero.Scanner.Api.Endpoints;

/// <summary>The places where bags are tracked, and the location codes of other systems that mean them.</summary>
public static class TrackingPointEndpoints
{
    public static IEndpointRouteBuilder MapTrackingPointEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/tracking/points")
            .RequireAuthorization(ScannerPolicies.AirportOrRamp);

        group.MapGet("/", GetAll)
            .WithName("GetTrackingPoints")
            .Produces<IReadOnlyList<TrackingPointDto>>();

        group.MapGet("/{id:int}", Get)
            .WithName("GetTrackingPoint")
            .Produces<TrackingPointDto>()
            .ProducesProblem(404);

        group.MapPost("/", Create)
            .WithName("CreateTrackingPoint")
            .RequireAuthorization(ScannerPolicies.AirportOperator)
            .AddEndpointFilter<EndPointValidationFilter<CreateTrackingPointRequest>>()
            .Produces<TrackingPointDto>(201)
            .ProducesProblem(409);

        group.MapPut("/{id:int}", Update)
            .WithName("UpdateTrackingPoint")
            .RequireAuthorization(ScannerPolicies.AirportOperator)
            .AddEndpointFilter<EndPointValidationFilter<UpdateTrackingPointRequest>>()
            .Produces<TrackingPointDto>()
            .ProducesProblem(404)
            .ProducesProblem(409);

        // A point is never removed, because tracking events refer to it.
        group.MapDelete("/{id:int}", Deactivate)
            .WithName("DeactivateTrackingPoint")
            .RequireAuthorization(ScannerPolicies.AirportOperator)
            .Produces(204)
            .ProducesProblem(404);

        group.MapGet("/{id:int}/aliases", GetAliases)
            .WithName("GetTrackingPointAliases")
            .Produces<IReadOnlyList<TrackingPointAliasDto>>()
            .ProducesProblem(404);

        group.MapPost("/{id:int}/aliases", CreateAlias)
            .WithName("CreateTrackingPointAlias")
            .RequireAuthorization(ScannerPolicies.AirportOperator)
            .AddEndpointFilter<EndPointValidationFilter<CreateTrackingPointAliasRequest>>()
            .Produces<TrackingPointAliasDto>(201)
            .ProducesProblem(404)
            .ProducesProblem(409);

        group.MapDelete("/{id:int}/aliases/{aliasId:int}", DeleteAlias)
            .WithName("DeleteTrackingPointAlias")
            .RequireAuthorization(ScannerPolicies.AirportOperator)
            .Produces(204)
            .ProducesProblem(404);

        return app;
    }

    private static async Task<Ok<IReadOnlyList<TrackingPointDto>>> GetAll(IScannerDbContext db, bool includeInactive = false, CancellationToken ct = default)
    {
        var points = await db.TrackingPointSet
            .AsNoTracking()
            .Where(p => includeInactive || p.IsActive)
            .OrderBy(p => p.AirportCode).ThenBy(p => p.Code)
            .ToListAsync(ct);

        return TypedResults.Ok<IReadOnlyList<TrackingPointDto>>([.. points.Select(ToDto)]);
    }

    private static async Task<Results<Ok<TrackingPointDto>, NotFound>> Get(int id, IScannerDbContext db, CancellationToken ct) =>
        await db.TrackingPointSet.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, ct) is { } point
            ? TypedResults.Ok(ToDto(point))
            : TypedResults.NotFound();

    private static async Task<Results<Created<TrackingPointDto>, BadRequest<string>, Conflict<string>>> Create(
        CreateTrackingPointRequest request, IScannerDbContext db, ITenantContext tenant, ITenantStore tenants, CancellationToken ct)
    {
        var airport = string.IsNullOrEmpty(request.AirportCode)
            ? (await tenants.FindAsync(tenant.TenantId, ct))?.HomeAirport.Trim()
            : request.AirportCode;
        if (airport is not { Length: 3 })
            return TypedResults.BadRequest("Airport code is required: the tenant has no home airport.");

        var point = TrackingPoint.Create(airport, request.TerminalCode, request.Code, request.Name, Parse<TrackingPointType>(request.PointType),
            Parse<TrackingStage>(request.Stage753), Parse<TrackingDirection>(request.Direction), request.RequiresContainer, request.CountsAsAircraftLoad);
        if (await db.TrackingPointSet.AnyAsync(p => p.AirportCode == point.AirportCode && p.Code == point.Code, ct))
            return TypedResults.Conflict("This airport already has a tracking point with this code.");

        db.TrackingPointSet.Add(point);
        await db.SaveChangesAsync(ct);

        return TypedResults.Created($"/api/tracking/points/{point.Id}", ToDto(point));
    }

    private static async Task<Results<Ok<TrackingPointDto>, NotFound, Conflict<string>>> Update(
        int id, UpdateTrackingPointRequest request, IScannerDbContext db, CancellationToken ct)
    {
        var point = await db.TrackingPointSet.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (point is null)
            return TypedResults.NotFound();

        point.Update(request.AirportCode, request.TerminalCode, request.Code, request.Name, Parse<TrackingPointType>(request.PointType),
            Parse<TrackingStage>(request.Stage753), Parse<TrackingDirection>(request.Direction), request.RequiresContainer, request.CountsAsAircraftLoad);
        point.SetActive(request.IsActive);
        if (await db.TrackingPointSet.AnyAsync(p => p.Id != id && p.AirportCode == point.AirportCode && p.Code == point.Code, ct))
            return TypedResults.Conflict("This airport already has a tracking point with this code.");

        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(ToDto(point));
    }

    private static async Task<Results<NoContent, NotFound>> Deactivate(int id, IScannerDbContext db, CancellationToken ct)
    {
        var point = await db.TrackingPointSet.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (point is null)
            return TypedResults.NotFound();

        point.SetActive(false);
        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<IReadOnlyList<TrackingPointAliasDto>>, NotFound>> GetAliases(int id, IScannerDbContext db, CancellationToken ct)
    {
        if (!await db.TrackingPointSet.AnyAsync(p => p.Id == id, ct))
            return TypedResults.NotFound();

        var aliases = await db.TrackingPointAliasSet
            .AsNoTracking()
            .Where(a => a.TrackingPointId == id)
            .OrderBy(a => a.Code)
            .Select(a => new TrackingPointAliasDto(a.Id, a.TrackingPointId, a.Code))
            .ToListAsync(ct);

        return TypedResults.Ok<IReadOnlyList<TrackingPointAliasDto>>(aliases);
    }

    private static async Task<Results<Created<TrackingPointAliasDto>, NotFound, Conflict<string>>> CreateAlias(
        int id, CreateTrackingPointAliasRequest request, IScannerDbContext db, CancellationToken ct)
    {
        if (!await db.TrackingPointSet.AnyAsync(p => p.Id == id, ct))
            return TypedResults.NotFound();

        var alias = TrackingPointAlias.Create(id, request.Code);
        if (await db.TrackingPointAliasSet.AnyAsync(a => a.Code == alias.Code, ct))
            return TypedResults.Conflict("This location code is already mapped to a tracking point.");

        db.TrackingPointAliasSet.Add(alias);
        await db.SaveChangesAsync(ct);

        return TypedResults.Created($"/api/tracking/points/{id}/aliases/{alias.Id}", new TrackingPointAliasDto(alias.Id, alias.TrackingPointId, alias.Code));
    }

    private static async Task<Results<NoContent, NotFound>> DeleteAlias(int id, int aliasId, IScannerDbContext db, CancellationToken ct)
    {
        var alias = await db.TrackingPointAliasSet.FirstOrDefaultAsync(a => a.Id == aliasId && a.TrackingPointId == id, ct);
        if (alias is null)
            return TypedResults.NotFound();

        db.TrackingPointAliasSet.Remove(alias);
        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }

    // The validator has checked the name.
    private static T Parse<T>(string name) where T : struct, Enum => Enum.Parse<T>(name, ignoreCase: true);

    private static TrackingPointDto ToDto(TrackingPoint p) => new(p.Id, p.AirportCode, p.TerminalCode, p.Code, p.Name,
        p.PointType.ToString(), p.Stage753.ToString(), p.Direction.ToString(), p.RequiresContainer, p.CountsAsAircraftLoad, p.IsActive);
}
