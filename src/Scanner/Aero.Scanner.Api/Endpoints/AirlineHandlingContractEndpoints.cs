using Aero.Scanner.Api.Extensions;
using Aero.Scanner.Application.Interfaces;
using Aero.Scanner.Contracts.Consts;
using Aero.Scanner.Contracts.Dtos;
using Aero.Scanner.Contracts.Requests;
using Aero.Scanner.Domain.Aggregates.HandlingContracts;
using Aero.Scanner.Domain.Enums;
using Aero.Shared.WebUtilities.Validations;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Aero.Scanner.Api.Endpoints;

public static class AirlineHandlingContractEndpoints
{
    public static IEndpointRouteBuilder MapHandlingContractEndpoints(this IEndpointRouteBuilder app)
    {
        // Admin only: contracts decide which handling company serves which airline.
        var group = app.MapGroup("/api/handling-contracts")
            .RequireAuthorization(ScannerPolicies.AirportOperator);

        group.MapGet("/", GetAll)
            .WithName("GetAllHandlingContracts")
            .Produces<IReadOnlyList<AirlineHandlingContractDto>>();

        group.MapGet("/{id:int}", GetById)
            .WithName("GetHandlingContractById")
            .Produces<AirlineHandlingContractDto>()
            .ProducesProblem(404);

        group.MapPost("/", Create)
            .WithName("CreateHandlingContract")
            .AddEndpointFilter<EndPointValidationFilter<CreateAirlineHandlingContractRequest>>()
            .Produces<AirlineHandlingContractDto>(201)
            .ProducesProblem(400)
            .ProducesProblem(409);

        group.MapPut("/{id:int}", Update)
            .WithName("UpdateHandlingContract")
            .AddEndpointFilter<EndPointValidationFilter<UpdateAirlineHandlingContractRequest>>()
            .Produces<AirlineHandlingContractDto>()
            .ProducesProblem(400)
            .ProducesProblem(404);

        group.MapPost("/{id:int}/deactivate", Deactivate)
            .WithName("DeactivateHandlingContract")
            .Produces(204)
            .ProducesProblem(404);

        group.MapDelete("/{id:int}", Delete)
            .WithName("DeleteHandlingContract")
            .Produces(204)
            .ProducesProblem(404);

        return app;
    }

    // ── Handlers ─────────────────────────────────────────────────────────────

    private static async Task<Ok<IReadOnlyList<AirlineHandlingContractDto>>> GetAll(
        IScannerDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var userCompanyCode = httpContext.GetCompanyCode();
        var isHandlingAgent = httpContext.IsHandlingAgent();

        var query = db.HandlingContractSet
            .Include(c => c.HandlingCompany)
            .Include(c => c.FlightNumbers)
            .AsNoTracking()
            .AsQueryable();

        // Handling agents see only their own company's contracts
        if (isHandlingAgent)
            query = query.Where(c => c.HandlingCompanyCode == userCompanyCode);

        var contracts = await query
            .OrderBy(c => c.AirlineCode)
            .ThenBy(c => c.ValidFrom)
            .ToListAsync(ct);

        return TypedResults.Ok<IReadOnlyList<AirlineHandlingContractDto>>(
            [.. contracts.Select(ToDto)]);
    }

    private static async Task<Results<Ok<AirlineHandlingContractDto>, NotFound>> GetById(
        int id,
        IScannerDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var userCompanyCode = httpContext.GetCompanyCode();
        var isHandlingAgent = httpContext.IsHandlingAgent();

        var contract = await db.HandlingContractSet
            .Include(c => c.HandlingCompany)
            .Include(c => c.FlightNumbers)
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == id, ct);

        if (contract is null) return TypedResults.NotFound();

        // Handling agents cannot see other companies' contracts
        if (isHandlingAgent && contract.HandlingCompanyCode != userCompanyCode)
            return TypedResults.NotFound();

        return TypedResults.Ok(ToDto(contract));
    }

    private static async Task<Results<Created<AirlineHandlingContractDto>, BadRequest<string>, Conflict<string>>> Create(
        CreateAirlineHandlingContractRequest request,
        IScannerDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var userCompanyCode = httpContext.GetCompanyCode();
        var isHandlingAgent = httpContext.IsHandlingAgent();

        // Handling agents can only create contracts for their own company
        var effectiveCompanyCode = isHandlingAgent ? userCompanyCode : request.HandlingCompanyCode;

        var company = await db.CompanySet.FindAsync([effectiveCompanyCode], ct);
        if (company is null)
            return TypedResults.BadRequest($"Company with id {effectiveCompanyCode} not found.");
        if (company.Type != CompanyType.HandlingAgent)
            return TypedResults.BadRequest("The selected company must be a HandlingAgent.");

        var airlineCode = request.AirlineCode.ToUpperInvariant().Trim();

        // The date picker sends Kind=Unspecified; Npgsql only accepts UTC for timestamptz parameters.
        var validFrom = DateTime.SpecifyKind(request.ValidFrom, DateTimeKind.Utc);
        var validTo = DateTime.SpecifyKind(request.ValidTo, DateTimeKind.Utc);

        var overlap = await db.HandlingContractSet
            .AnyAsync(c => c.IsActive
                        && c.HandlingCompanyCode == effectiveCompanyCode
                        && c.AirlineCode == airlineCode
                        && c.ValidFrom < validTo
                        && c.ValidTo > validFrom, ct);

        if (overlap)
            return TypedResults.Conflict(
                $"An active contract for airline '{airlineCode}' already exists within the requested date range for this company.");

        var contract = AirlineHandlingContract.Create(
            airlineCode,
            effectiveCompanyCode,
            request.ValidFrom,
            request.ValidTo,
            request.Notes);

        db.HandlingContractSet.Add(contract);
        await db.SaveChangesAsync(ct); // Save first to get the generated Id

        if (request.FlightNumbers.Count > 0)
        {
            contract.SetFlightNumbers(request.FlightNumbers);
            await db.SaveChangesAsync(ct);
        }

        await db.Entry(contract).Reference(c => c.HandlingCompany).LoadAsync(ct);

        return TypedResults.Created($"/api/handling-contracts/{contract.Id}", ToDto(contract));
    }

    private static async Task<Results<Ok<AirlineHandlingContractDto>, BadRequest<string>, NotFound>> Update(
        int id,
        UpdateAirlineHandlingContractRequest request,
        IScannerDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var userCompanyCode = httpContext.GetCompanyCode();
        var isHandlingAgent = httpContext.IsHandlingAgent();

        var contract = await db.HandlingContractSet
            .Include(c => c.HandlingCompany)
            .Include(c => c.FlightNumbers)
            .FirstOrDefaultAsync(c => c.Id == id, ct);

        if (contract is null) return TypedResults.NotFound();

        // Handling agents can only modify their own contracts
        if (isHandlingAgent && contract.HandlingCompanyCode != userCompanyCode)
            return TypedResults.NotFound();

        // Handling agents cannot reassign the contract to a different company
        var effectiveCompanyCode = isHandlingAgent ? userCompanyCode : request.HandlingCompanyCode;

        var company = await db.CompanySet.FindAsync([effectiveCompanyCode], ct);
        if (company is null)
            return TypedResults.BadRequest($"Company with id {effectiveCompanyCode} not found.");
        if (company.Type != CompanyType.HandlingAgent)
            return TypedResults.BadRequest("The selected company must be a HandlingAgent.");

        contract.Update(
            request.AirlineCode,
            effectiveCompanyCode,
            request.ValidFrom,
            request.ValidTo,
            request.Notes);

        contract.SetFlightNumbers(request.FlightNumbers);

        await db.SaveChangesAsync(ct);
        await db.Entry(contract).Reference(c => c.HandlingCompany).LoadAsync(ct);

        return TypedResults.Ok(ToDto(contract));
    }

    private static async Task<Results<NoContent, NotFound>> Deactivate(
        int id,
        IScannerDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var userCompanyCode = httpContext.GetCompanyCode();
        var isHandlingAgent = httpContext.IsHandlingAgent();

        var contract = await db.HandlingContractSet.FindAsync([id], ct);
        if (contract is null) return TypedResults.NotFound();

        // Handling agents can only deactivate their own contracts
        if (isHandlingAgent && contract.HandlingCompanyCode != userCompanyCode)
            return TypedResults.NotFound();

        contract.Deactivate();
        await db.SaveChangesAsync(ct);

        return TypedResults.NoContent();
    }

    private static async Task<Results<NoContent, NotFound>> Delete(
        int id,
        IScannerDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var userCompanyCode = httpContext.GetCompanyCode();
        var isHandlingAgent = httpContext.IsHandlingAgent();

        var contract = await db.HandlingContractSet
            .Include(c => c.FlightNumbers)
            .FirstOrDefaultAsync(c => c.Id == id, ct);
        if (contract is null) return TypedResults.NotFound();

        if (isHandlingAgent && contract.HandlingCompanyCode != userCompanyCode)
            return TypedResults.NotFound();

        db.HandlingContractSet.Remove(contract);
        await db.SaveChangesAsync(ct);

        return TypedResults.NoContent();
    }

    // ── Mapping ───────────────────────────────────────────────────────────────

    private static AirlineHandlingContractDto ToDto(AirlineHandlingContract c) => new(
        Id: c.Id,
        AirlineCode: c.AirlineCode,
        HandlingCompanyName: c.HandlingCompany.Name,
        HandlingCompanyCode: c.HandlingCompany.Code,
        ValidFrom: c.ValidFrom,
        ValidTo: c.ValidTo,
        IsActive: c.IsActive,
        Notes: c.Notes,
        FlightNumbers: [.. c.FlightNumbers.Select(fn => fn.FlightNumber).OrderBy(fn => fn)],
        CreatedAt: c.CreatedAt,
        UpdatedAt: c.UpdatedAt);
}
