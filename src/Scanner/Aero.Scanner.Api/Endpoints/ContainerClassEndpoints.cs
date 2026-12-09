using Aero.Scanner.Application.Interfaces;
using Aero.Scanner.Contracts.Consts;
using Aero.Scanner.Contracts.Dtos;
using Aero.Scanner.Contracts.Requests;
using Aero.Scanner.Domain.Aggregates.Containers;
using Aero.Shared.WebUtilities.Validations;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Aero.Scanner.Api.Endpoints;

public static class ContainerClassEndpoints
{
    public static IEndpointRouteBuilder MapContainerClassEndpoints(this IEndpointRouteBuilder app)
    {
        // Reference data is readable by any signed-in user (the container panel needs it); changes are admin only.
        var group = app.MapGroup("/api/container-classes")
            .RequireAuthorization();

        group.MapGet("/", GetAll)
            .WithName("GetAllContainerClasses")
            .Produces<IReadOnlyList<ContainerClassDto>>();

        group.MapGet("/{typeCode}", GetByKey)
            .WithName("GetContainerClass")
            .Produces<ContainerClassDto>()
            .ProducesProblem(404);

        group.MapPost("/", Create)
            .WithName("CreateContainerClass")
            .RequireAuthorization(ScannerPolicies.AirportOperator)
            .AddEndpointFilter<EndPointValidationFilter<CreateContainerClassRequest>>()
            .Produces<ContainerClassDto>(201)
            .ProducesProblem(409);

        group.MapPut("/{typeCode}", Update)
            .WithName("UpdateContainerClass")
            .RequireAuthorization(ScannerPolicies.AirportOperator)
            .AddEndpointFilter<EndPointValidationFilter<UpdateContainerClassRequest>>()
            .Produces<ContainerClassDto>()
            .ProducesProblem(404);

        group.MapDelete("/{typeCode}", Delete)
            .WithName("DeleteContainerClass")
            .RequireAuthorization(ScannerPolicies.AirportOperator)
            .Produces(204)
            .ProducesProblem(404);

        return app;
    }

    private static async Task<Ok<IReadOnlyList<ContainerClassDto>>> GetAll(
        IScannerDbContext db, CancellationToken ct)
    {
        var items = await db.ContainerTypeClassSet
            .AsNoTracking()
            .OrderBy(c => c.TypeCode)
            .Select(c => ToDto(c))
            .ToListAsync(ct);

        return TypedResults.Ok<IReadOnlyList<ContainerClassDto>>(items);
    }

    private static async Task<Results<Ok<ContainerClassDto>, NotFound>> GetByKey(
        string typeCode, [FromQuery] string? classCode, IScannerDbContext db, CancellationToken ct)
    {
        var item = await db.ContainerTypeClassSet.AsNoTracking()
            .FirstOrDefaultAsync(c => c.TypeCode == typeCode.ToUpperInvariant() && c.ClassCode == (classCode ?? "").ToUpperInvariant().Trim(), ct);

        return item is null ? TypedResults.NotFound() : TypedResults.Ok(ToDto(item));
    }

    private static async Task<Results<Created<ContainerClassDto>, Conflict<string>>> Create(
        CreateContainerClassRequest request, IScannerDbContext db, CancellationToken ct)
    {
        var exists = await db.ContainerTypeClassSet
            .AnyAsync(c => c.TypeCode == request.ContainerTypeCode && c.ClassCode == request.ClassCode.Trim(), ct);

        if (exists)
            return TypedResults.Conflict($"Container class '{request.ContainerTypeCode}/{request.ClassCode}' already exists.");

        var item = ContainerTypeClass.Create(request.ContainerTypeCode, request.ClassCode, request.Description);
        db.ContainerTypeClassSet.Add(item);
        await db.SaveChangesAsync(ct);

        return TypedResults.Created($"/api/container-classes/{item.TypeCode}?classCode={item.ClassCode}", ToDto(item));
    }

    private static async Task<Results<Ok<ContainerClassDto>, NotFound>> Update(
        string typeCode, [FromQuery] string? classCode,
        UpdateContainerClassRequest request, IScannerDbContext db, CancellationToken ct)
    {
        var item = await db.ContainerTypeClassSet
            .FirstOrDefaultAsync(c => c.TypeCode == typeCode && c.ClassCode == (classCode ?? "").Trim(), ct);

        if (item is null) return TypedResults.NotFound();

        item.Update(request.Description);
        await db.SaveChangesAsync(ct);

        return TypedResults.Ok(ToDto(item));
    }

    private static async Task<Results<NoContent, NotFound>> Delete(
        string typeCode, [FromQuery] string? classCode, IScannerDbContext db, CancellationToken ct)
    {
        var item = await db.ContainerTypeClassSet
            .FirstOrDefaultAsync(c => c.TypeCode == typeCode.ToUpperInvariant() && c.ClassCode == (classCode ?? "").ToUpperInvariant().Trim(), ct);

        if (item is null) return TypedResults.NotFound();

        db.ContainerTypeClassSet.Remove(item);
        await db.SaveChangesAsync(ct);

        return TypedResults.NoContent();
    }

    private static ContainerClassDto ToDto(ContainerTypeClass c) =>
        new(c.TypeCode, c.ClassCode, c.Description);
}
