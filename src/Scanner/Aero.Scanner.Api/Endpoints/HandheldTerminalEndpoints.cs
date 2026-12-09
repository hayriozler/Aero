using Aero.Scanner.Api.Extensions;
using Aero.Scanner.Application.Interfaces;
using Aero.Scanner.Contracts.Consts;
using Aero.Scanner.Contracts.Dtos;
using Aero.Scanner.Contracts.Requests;
using Aero.Scanner.Domain.Aggregates.HHTs;
using Aero.Shared.WebUtilities.Validations;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Aero.Scanner.Api.Endpoints;

public static class HandheldTerminalEndpoints
{
    public static IEndpointRouteBuilder MapHandheldTerminalEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/hht")
            .RequireAuthorization(ScannerPolicies.AirportOrRamp);

        group.MapGet("/", GetAll)
            .WithName("GetAllHht")
            .Produces<IReadOnlyList<HandheldTerminalDto>>();

        group.MapGet("/{id:int}", GetById)
            .WithName("GetHhtById")
            .Produces<HandheldTerminalDto>()
            .ProducesProblem(404);

        group.MapPost("/", Create)
            .RequireAuthorization([ScannerPolicies.AirportOperator])
            .WithName("CreateHht")
            .AddEndpointFilter<EndPointValidationFilter<CreateHandheldTerminalRequest>>()
            .Produces<HandheldTerminalDto>(201)
            .ProducesProblem(400)
            .ProducesProblem(403)
            .ProducesProblem(409);

        group.MapPut("/{id:int}", Update)
            .RequireAuthorization([ScannerPolicies.AirportOperator])
            .WithName("UpdateHht")
            .AddEndpointFilter<EndPointValidationFilter<UpdateHandheldTerminalRequest>>()
            .Produces<HandheldTerminalDto>()
            .ProducesProblem(403)
            .ProducesProblem(404);

        group.MapPost("/{id:int}/assign", Assign)
            .WithName("AssignHht")
            .AddEndpointFilter<EndPointValidationFilter<AssignHandheldTerminalRequest>>()
            .Produces<HandheldTerminalDto>()
            .ProducesProblem(400)
            .ProducesProblem(403)
            .ProducesProblem(404);

        group.MapDelete("/{id:int}/assign", Unassign)
            .WithName("UnassignHht")
            .Produces<HandheldTerminalDto>()
            .ProducesProblem(403)
            .ProducesProblem(404);

        // Any signed-in role may look up one terminal by its device id (the id the handheld has in its own settings),
        // so every user can see at least their own device. A handling agent only gets a terminal assigned to its company.
        app.MapGroup("/api/hht")
            .RequireAuthorization(ScannerPolicies.AnyRole)
            .MapGet("/device/{deviceId}", GetByDeviceId)
            .WithName("GetHhtByDeviceId")
            .Produces<HandheldTerminalDto>()
            .ProducesProblem(404);

        return app;
    }

    private static async Task<Results<Ok<HandheldTerminalDto>, NotFound>> GetByDeviceId(
        string deviceId, HttpContext ctx, IScannerDbContext db, CancellationToken ct)
    {
        var (companyCode, isAirport) = ctx.GetCompanyContext();
        var id = deviceId.Trim().ToUpperInvariant();

        var hht = await db.HandheldTerminalSet
            .AsNoTracking()
            .Include(h => h.AssignedCompany)
            .FirstOrDefaultAsync(h => h.DeviceId == id, ct);

        if (hht is null) return TypedResults.NotFound();
        if (!isAirport && hht.AssignedCompanyCode != companyCode) return TypedResults.NotFound();

        return TypedResults.Ok(ToDto(hht));
    }

    private static async Task<Ok<IReadOnlyList<HandheldTerminalDto>>> GetAll(
        HttpContext ctx, IScannerDbContext db, CancellationToken ct)
    {
        var (companyCode, isAirport) = ctx.GetCompanyContext();

        var query = db.HandheldTerminalSet
            .AsNoTracking()
            .Include(h => h.AssignedCompany)
            .AsQueryable();

        // Handling agents see only their assigned terminals
        if (!isAirport)
            query = query.Where(h => h.AssignedCompanyCode == companyCode);

        var terminals = await query
            .OrderBy(h => h.DeviceId)
            .Select(h => ToDto(h))
            .ToListAsync(ct);

        return TypedResults.Ok<IReadOnlyList<HandheldTerminalDto>>(terminals);
    }

    private static async Task<Results<Ok<HandheldTerminalDto>, NotFound>> GetById(
        int id, HttpContext ctx, IScannerDbContext db, CancellationToken ct)
    {
        var (companyCode, isAirport) = ctx.GetCompanyContext();

        var hht = await db.HandheldTerminalSet
            .AsNoTracking()
            .Include(h => h.AssignedCompany)
            .FirstOrDefaultAsync(h => h.Id == id, ct);

        if (hht is null) return TypedResults.NotFound();
        if (!isAirport && hht.AssignedCompanyCode != companyCode) return TypedResults.NotFound();

        return TypedResults.Ok(ToDto(hht));
    }

    private static async Task<Results<Created<HandheldTerminalDto>, BadRequest<string>, ForbidHttpResult, Conflict<string>>> Create(
        CreateHandheldTerminalRequest request, HttpContext ctx, IScannerDbContext db, CancellationToken ct)
    {
        if (!ctx.IsAirportOperator()) return TypedResults.Forbid();

        var exists = await db.HandheldTerminalSet
            .AnyAsync(h => h.DeviceId == request.DeviceId.ToUpperInvariant().Trim(), ct);
        if (exists) return TypedResults.Conflict($"Device ID '{request.DeviceId}' already exists.");

        var hht = HandheldTerminal.Create(request.DeviceId, request.Name, request.SerialNumber, request.Model);
        db.HandheldTerminalSet.Add(hht);
        await db.SaveChangesAsync(ct);

        return TypedResults.Created($"/api/hht/{hht.Id}", ToDto(hht));
    }

    private static async Task<Results<Ok<HandheldTerminalDto>, ForbidHttpResult, NotFound>> Update(
        int id, UpdateHandheldTerminalRequest request, HttpContext ctx, IScannerDbContext db, CancellationToken ct)
    {
        if (!ctx.IsAirportOperator()) return TypedResults.Forbid();

        var hht = await db.HandheldTerminalSet.Include(h => h.AssignedCompany).FirstOrDefaultAsync(h => h.Id == id, ct);
        if (hht is null) return TypedResults.NotFound();

        hht.Update(request.Name, request.SerialNumber, request.Model);
        await db.SaveChangesAsync(ct);

        return TypedResults.Ok(ToDto(hht));
    }

    private static async Task<Results<Ok<HandheldTerminalDto>, BadRequest<string>, ForbidHttpResult, NotFound>> Assign(
        int id, AssignHandheldTerminalRequest request, HttpContext ctx, IScannerDbContext db, CancellationToken ct)
    {
        if (!ctx.IsAirportOperator()) return TypedResults.Forbid();

        var hht = await db.HandheldTerminalSet.Include(h => h.AssignedCompany).FirstOrDefaultAsync(h => h.Id == id, ct);
        if (hht is null) return TypedResults.NotFound();

        var company = await db.CompanySet.FindAsync([request.HandlingCompanyCode], ct);
        if (company is null) return TypedResults.BadRequest("Handling company not found.");

        hht.AssignToCompany(request.HandlingCompanyCode);
        await db.SaveChangesAsync(ct);

        // Reload navigation
        await db.Entry(hht).Reference(h => h.AssignedCompany).LoadAsync(ct);
        return TypedResults.Ok(ToDto(hht));
    }

    private static async Task<Results<Ok<HandheldTerminalDto>, ForbidHttpResult, NotFound>> Unassign(
        int id, HttpContext ctx, IScannerDbContext db, CancellationToken ct)
    {
        if (!ctx.IsAirportOperator()) return TypedResults.Forbid();

        var hht = await db.HandheldTerminalSet.Include(h => h.AssignedCompany).FirstOrDefaultAsync(h => h.Id == id, ct);
        if (hht is null) return TypedResults.NotFound();

        hht.Unassign();
        await db.SaveChangesAsync(ct);

        return TypedResults.Ok(ToDto(hht));
    }

    private static HandheldTerminalDto ToDto(HandheldTerminal h) => new(
        h.Id,
        h.DeviceId,
        h.Name,
        h.SerialNumber,
        h.Model,
        h.AssignedCompanyCode,
        h.AssignedCompany?.Name,
        h.AssignedAt,
        h.CreatedAt);
}
