using Aero.Scanner.Application;
using Aero.Scanner.Application.Interfaces;
using Aero.Scanner.Contracts.Consts;
using Aero.Scanner.Contracts.Dtos;
using Aero.Scanner.Contracts.Requests;
using Aero.Scanner.Domain.Aggregates.Mappings;
using Aero.Shared.WebUtilities.Validations;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Aero.Scanner.Api.Endpoints;

public static class FlightStatusMapEndpoints
{
    public static IEndpointRouteBuilder MapFlightStatusMapEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/flight-status-maps")
            .RequireAuthorization(ScannerPolicies.AirportOperator);

        group.MapGet("/", GetAll)
            .WithName("GetFlightStatusMaps")
            .Produces<IReadOnlyList<FlightStatusMapDto>>();

        group.MapGet("/targets/{direction}", (string direction) => TypedResults.Ok(FlightStatusNames.For(direction)))
            .WithName("GetFlightStatusMapTargets");

        group.MapPost("/", Create)
            .WithName("CreateFlightStatusMap")
            .AddEndpointFilter<EndPointValidationFilter<CreateFlightStatusMapRequest>>()
            .Produces<FlightStatusMapDto>(201)
            .ProducesProblem(409);

        group.MapPut("/{direction}/{sourceStatus}", Update)
            .WithName("UpdateFlightStatusMap")
            .AddEndpointFilter<EndPointValidationFilter<UpdateFlightStatusMapRequest>>()
            .Produces<FlightStatusMapDto>()
            .ProducesProblem(404);

        group.MapDelete("/{direction}/{sourceStatus}", Delete)
            .WithName("DeleteFlightStatusMap")
            .Produces(204)
            .ProducesProblem(404);

        return app;
    }

    private static async Task<Ok<IReadOnlyList<FlightStatusMapDto>>> GetAll(IScannerDbContext db, CancellationToken ct)
    {
        var items = await db.FlightStatusMapSet
            .AsNoTracking()
            .OrderBy(m => m.Direction).ThenBy(m => m.SourceStatus)
            .Select(m => ToDto(m))
            .ToListAsync(ct);

        return TypedResults.Ok<IReadOnlyList<FlightStatusMapDto>>(items);
    }

    private static async Task<Results<Created<FlightStatusMapDto>, Conflict<string>>> Create(
        CreateFlightStatusMapRequest request, IScannerDbContext db, CancellationToken ct)
    {
        var source = request.SourceStatus.Trim().ToUpperInvariant();
        if (await db.FlightStatusMapSet.AnyAsync(m => m.Direction == request.Direction && m.SourceStatus == source, ct))
            return TypedResults.Conflict("A mapping for this direction and flight status already exists.");

        var map = FlightStatusMap.Create(request.Direction, request.SourceStatus, request.TargetStatus);
        db.FlightStatusMapSet.Add(map);
        await db.SaveChangesAsync(ct);

        return TypedResults.Created($"/api/flight-status-maps/{map.Direction}/{map.SourceStatus}", ToDto(map));
    }

    private static async Task<Results<Ok<FlightStatusMapDto>, NotFound, BadRequest<string>>> Update(
        string direction, string sourceStatus, UpdateFlightStatusMapRequest request, IScannerDbContext db, CancellationToken ct)
    {
        var map = await db.FlightStatusMapSet.FirstOrDefaultAsync(m => m.Direction == direction && m.SourceStatus == sourceStatus, ct);
        if (map is null) return TypedResults.NotFound();
        if (!FlightStatusNames.IsValid(direction, request.TargetStatus))
            return TypedResults.BadRequest("Choose one of the Scanner statuses for this direction.");

        map.Update(request.TargetStatus);
        await db.SaveChangesAsync(ct);

        return TypedResults.Ok(ToDto(map));
    }

    private static async Task<Results<NoContent, NotFound>> Delete(
        string direction, string sourceStatus, IScannerDbContext db, CancellationToken ct)
    {
        var map = await db.FlightStatusMapSet.FirstOrDefaultAsync(m => m.Direction == direction && m.SourceStatus == sourceStatus, ct);
        if (map is null) return TypedResults.NotFound();

        db.FlightStatusMapSet.Remove(map);
        await db.SaveChangesAsync(ct);

        return TypedResults.NoContent();
    }

    private static FlightStatusMapDto ToDto(FlightStatusMap m) => new(m.Direction, m.SourceStatus, m.TargetStatus);
}
