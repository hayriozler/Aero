using Aero.Scanner.Api.Extensions;
using Aero.Scanner.Application.Interfaces;
using Aero.Scanner.Contracts.Consts;
using Aero.Scanner.Contracts.Dtos;
using Aero.Scanner.Contracts.Requests;
using Aero.Scanner.Domain.Aggregates.Flights;
using Aero.Shared.WebUtilities.Validations;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Aero.Scanner.Api.Endpoints;

public static class ContainerEndpoints
{
    public static IEndpointRouteBuilder MapContainerEndpoints(this IEndpointRouteBuilder app)
    {
        // Read endpoints — any authenticated user (handling agents, ramp supervisors, etc.)
        var readGroup = app.MapGroup("/api/containers")
            .RequireAuthorization();

        readGroup.MapGet("/", GetByFlight)
            .WithName("GetContainersByFlight")
            .Produces<IReadOnlyList<ContainerDto>>()
            .ProducesProblem(400);

        readGroup.MapGet("/{id:int}", GetById)
            .WithName("GetContainerById")
            .Produces<ContainerDto>()
            .ProducesProblem(404);

        // Create — airport operator or ramp supervisor (handling agent)
        var createGroup = app.MapGroup("/api/containers")
            .RequireAuthorization(ScannerPolicies.AirportOrRamp);

        createGroup.MapPost("/", Create)
            .WithName("CreateContainer")
            .AddEndpointFilter<EndPointValidationFilter<CreateContainerRequest>>()
            .Produces<ContainerDto>(201)
            .ProducesProblem(400)
            .ProducesProblem(404);

        // Add and change — airport operator or ramp agent
        createGroup.MapPut("/{id:int}", Update)
            .WithName("UpdateContainer")
            .AddEndpointFilter<EndPointValidationFilter<UpdateContainerRequest>>()
            .Produces<ContainerDto>()
            .ProducesProblem(400)
            .ProducesProblem(404);

        // Changing a vehicle is open to ramp agents like adding one; only deleting stays with the airport operator.
        var editGroup = app.MapGroup("/api/containers")
            .RequireAuthorization(ScannerPolicies.AirportOperator);

        editGroup.MapDelete("/{id:int}", Delete)
            .WithName("DeleteContainer")
            .Produces(204)
            .ProducesProblem(404);

        return app;
    }

    private static async Task<Results<Ok<IReadOnlyList<ContainerDto>>, BadRequest<string>>> GetByFlight(
        int flightId, IScannerDbContext db, HttpContext ctx, CancellationToken ct)
    {
        if (flightId <= 0)
            return TypedResults.BadRequest("flightId is required.");

        // A handling agent only gets containers of its own flights; another company's flight yields an empty list.
        var containers = await db.ContainerSet
            .OwnedBy(ctx.GetCompanyScope(), db.DepartureFlightSet)
            .AsNoTracking()
            .Where(c => c.FlightId == flightId)
            .OrderBy(c => c.ContainerCode)
            .Select(c => ToDto(c))
            .ToListAsync(ct);

        return TypedResults.Ok<IReadOnlyList<ContainerDto>>(containers);
    }

    private static async Task<Results<Ok<ContainerDto>, NotFound>> GetById(
        int id, IScannerDbContext db, HttpContext ctx, CancellationToken ct)
    {
        var c = await db.ContainerSet.OwnedBy(ctx.GetCompanyScope(), db.DepartureFlightSet).AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        return c is null ? TypedResults.NotFound() : TypedResults.Ok(ToDto(c));
    }

    private static async Task<Results<Created<ContainerDto>, BadRequest<string>, NotFound>> Create(
        CreateContainerRequest request, IScannerDbContext db, HttpContext ctx, CancellationToken ct)
    {
        // The flight must be one the caller may reach, otherwise it is reported as not found.
        var flightExists = await db.DepartureFlightSet.OwnedBy(ctx.GetCompanyScope()).AnyAsync(f => f.Id == request.FlightId, ct);
        if (!flightExists)
            return TypedResults.NotFound();

        var username = ctx.User.FindFirst("unique_name")?.Value ?? "system";
        var container = Container.Create(
            request.FlightId,
            request.ContainerCode,
            request.ContainerTypeCode,
            request.ContainerStatusCode,
            request.ContainerClassCode,
            request.ContainerDestination);

        db.ContainerSet.Add(container);
        await db.SaveChangesAsync(ct);

        return TypedResults.Created($"/api/containers/{container.Id}", ToDto(container));
    }

    private static async Task<Results<Ok<ContainerDto>, BadRequest<string>, NotFound>> Update(
        int id, UpdateContainerRequest request, IScannerDbContext db, HttpContext ctx, CancellationToken ct)
    {
        var container = await db.ContainerSet.OwnedBy(ctx.GetCompanyScope(), db.DepartureFlightSet).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (container is null) return TypedResults.NotFound();

        var username = ctx.User.FindFirst("unique_name")?.Value ?? "system";
        container.Update(
            request.ContainerCode,
            request.ContainerTypeCode,
            request.ContainerStatusCode,
            request.ContainerClassCode,
            request.ContainerDestination);

        await db.SaveChangesAsync(ct);

        return TypedResults.Ok(ToDto(container));
    }

    private static async Task<Results<NoContent, NotFound>> Delete(
        int id, IScannerDbContext db, HttpContext ctx, CancellationToken ct)
    {
        var container = await db.ContainerSet.OwnedBy(ctx.GetCompanyScope(), db.DepartureFlightSet).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (container is null) return TypedResults.NotFound();

        db.ContainerSet.Remove(container);
        await db.SaveChangesAsync(ct);

        return TypedResults.NoContent();
    }

    private static ContainerDto ToDto(Container c) => new(
        c.Id, c.FlightId, c.ContainerCode, c.ContainerTypeCode,
        c.ContainerStatusCode, c.ContainerClassCode, c.ContainerDestination);
}
