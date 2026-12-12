using Aero.Scanner.Application.Interfaces;
using Aero.Scanner.Contracts.Consts;
using Aero.Scanner.Contracts.Dtos;
using Aero.Scanner.Contracts.Requests;
using Aero.Scanner.Domain.Aggregates.Mappings;
using Aero.Shared.WebUtilities.Validations;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Aero.Scanner.Api.Endpoints;

/// <summary>Per airline and flight number, how many days after departure the flight arrives. Used to match arrival bags to their flight.</summary>
public static class ArrivalDayOffsetEndpoints
{
    public static IEndpointRouteBuilder MapArrivalDayOffsetEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/arrival-day-offsets")
            .RequireAuthorization(ScannerPolicies.AirportOrRamp);

        group.MapGet("/", GetAll)
            .WithName("GetArrivalDayOffsets")
            .Produces<IReadOnlyList<ArrivalDayOffsetDto>>();

        group.MapPost("/", Create)
            .WithName("CreateArrivalDayOffset")
            .AddEndpointFilter<EndPointValidationFilter<CreateArrivalDayOffsetRequest>>()
            .Produces<ArrivalDayOffsetDto>(201)
            .ProducesProblem(409);

        group.MapPut("/{airlineCode}/{flightNumber}", Update)
            .WithName("UpdateArrivalDayOffset")
            .AddEndpointFilter<EndPointValidationFilter<UpdateArrivalDayOffsetRequest>>()
            .Produces<ArrivalDayOffsetDto>()
            .ProducesProblem(404);

        group.MapDelete("/{airlineCode}/{flightNumber}", Delete)
            .WithName("DeleteArrivalDayOffset")
            .RequireAuthorization(ScannerPolicies.AirportOperator)
            .Produces(204)
            .ProducesProblem(404);

        return app;
    }

    private static async Task<Ok<IReadOnlyList<ArrivalDayOffsetDto>>> GetAll(IScannerDbContext db, CancellationToken ct)
    {
        var items = await db.ArrivalDayOffsetSet
            .AsNoTracking()
            .OrderBy(o => o.AirlineCode).ThenBy(o => o.FlightNumber)
            .Select(o => new ArrivalDayOffsetDto(o.AirlineCode, o.FlightNumber, o.DaysAfterDeparture))
            .ToListAsync(ct);

        return TypedResults.Ok<IReadOnlyList<ArrivalDayOffsetDto>>(items);
    }

    private static async Task<Results<Created<ArrivalDayOffsetDto>, Conflict<string>>> Create(
        CreateArrivalDayOffsetRequest request, IScannerDbContext db, CancellationToken ct)
    {
        var offset = ArrivalDayOffset.Create(request.AirlineCode, request.FlightNumber, request.DaysAfterDeparture);
        if (await db.ArrivalDayOffsetSet.AnyAsync(o => o.AirlineCode == offset.AirlineCode && o.FlightNumber == offset.FlightNumber, ct))
            return TypedResults.Conflict("This airline and flight number already has an arrival day offset.");

        db.ArrivalDayOffsetSet.Add(offset);
        await db.SaveChangesAsync(ct);

        return TypedResults.Created($"/api/arrival-day-offsets/{offset.AirlineCode}/{offset.FlightNumber}", ToDto(offset));
    }

    private static async Task<Results<Ok<ArrivalDayOffsetDto>, NotFound>> Update(
        string airlineCode, string flightNumber, UpdateArrivalDayOffsetRequest request, IScannerDbContext db, CancellationToken ct)
    {
        var offset = await db.ArrivalDayOffsetSet.FirstOrDefaultAsync(o => o.AirlineCode == airlineCode && o.FlightNumber == flightNumber, ct);
        if (offset is null)
            return TypedResults.NotFound();

        offset.Update(request.DaysAfterDeparture);
        await db.SaveChangesAsync(ct);

        return TypedResults.Ok(ToDto(offset));
    }

    private static async Task<Results<NoContent, NotFound>> Delete(
        string airlineCode, string flightNumber, IScannerDbContext db, CancellationToken ct)
    {
        var offset = await db.ArrivalDayOffsetSet.FirstOrDefaultAsync(o => o.AirlineCode == airlineCode && o.FlightNumber == flightNumber, ct);
        if (offset is null)
            return TypedResults.NotFound();

        db.ArrivalDayOffsetSet.Remove(offset);
        await db.SaveChangesAsync(ct);

        return TypedResults.NoContent();
    }

    private static ArrivalDayOffsetDto ToDto(ArrivalDayOffset o) => new(o.AirlineCode, o.FlightNumber, o.DaysAfterDeparture);
}
