using Aero.Scanner.Api.Extensions;
using Aero.Scanner.Application.Interfaces;
using Aero.Scanner.Contracts.Consts;
using Aero.Scanner.Contracts.Dtos;
using Aero.Scanner.Contracts.Requests;
using Aero.Scanner.Domain.Aggregates.Companies;
using Aero.Scanner.Domain.Enums;
using Aero.Shared.WebUtilities.Validations;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Aero.Scanner.Api.Endpoints;

public static class CompanyEndpoints
{
    public static IEndpointRouteBuilder MapCompanyEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/companies")
            .RequireAuthorization(ScannerPolicies.AirportOrRamp);

        group.MapGet("/", GetAll)
            .WithName("GetAllCompanies")
            .Produces<IReadOnlyList<CompanyDto>>();

        group.MapGet("/{code}", GetByCode)
            .WithName("GetCompanyByCode")
            .Produces<CompanyDto>()
            .ProducesProblem(404);

        // Reads are scoped to the caller's own company inside the handlers. Writes change another
        // company's record (name, type), so they are for the airport operator only.
        group.MapPost("/", Create)
            .RequireAuthorization(ScannerPolicies.AirportOperator)
            .WithName("CreateCompany")
            .AddEndpointFilter<EndPointValidationFilter<CreateCompanyRequest>>()
            .Produces<CompanyDto>(201)
            .ProducesProblem(400)
            .ProducesProblem(409);

        group.MapPut("/{code}", Update)
            .RequireAuthorization(ScannerPolicies.AirportOperator)
            .WithName("UpdateCompany")
            .AddEndpointFilter<EndPointValidationFilter<UpdateCompanyRequest>>()
            .Produces<CompanyDto>()
            .ProducesProblem(400)
            .ProducesProblem(404);

        group.MapDelete("/{code}", Deactivate)
            .RequireAuthorization(ScannerPolicies.AirportOperator)
            .WithName("DeactivateCompany")
            .Produces(204)
            .ProducesProblem(404);

        return app;
    }

    private static async Task<Ok<IReadOnlyList<CompanyDto>>> GetAll(
        HttpContext ctx, IScannerDbContext db, CancellationToken ct)
    {
        var (callerCompanyCode, isAirport) = ctx.GetCompanyContext();

        var query = db.CompanySet.AsNoTracking().AsQueryable();
        if (!isAirport)
            query = query.Where(c => c.Code == callerCompanyCode);

        var companies = await query.OrderBy(c => c.Name).Select(c => ToDto(c)).ToListAsync(ct);
        return TypedResults.Ok<IReadOnlyList<CompanyDto>>(companies);
    }

    private static async Task<Results<Ok<CompanyDto>, NotFound>> GetByCode(
        string code, HttpContext ctx, IScannerDbContext db, CancellationToken ct)
    {
        var (callerCompanyCode, isAirport) = ctx.GetCompanyContext();

        var company = await db.CompanySet.AsNoTracking().FirstOrDefaultAsync(c => c.Code == code, ct);
        if (company is null) return TypedResults.NotFound();
        if (!isAirport && company.Code != callerCompanyCode) return TypedResults.NotFound();

        return TypedResults.Ok(ToDto(company));
    }

    private static async Task<Results<Created<CompanyDto>, BadRequest<string>, Conflict<string>>> Create(
        CreateCompanyRequest request, IScannerDbContext db, CancellationToken ct)
    {
        if (!Enum.TryParse<CompanyType>(request.Type, ignoreCase: true, out var type))
            return TypedResults.BadRequest($"Unknown company type '{request.Type}'.");

        // Company.Create upper-cases the code, so compare the normalised form or a lower-case duplicate gets through.
        var code = request.Code.Trim().ToUpperInvariant();
        var exists = await db.CompanySet.AnyAsync(c => c.Code == code, ct);
        if (exists)
            return TypedResults.Conflict($"A company with code '{code}' already exists.");

        // Named arguments: the signature is (code, name, type) and the two strings are easy to swap.
        var company = Company.Create(code: request.Code, name: request.Name, type: type, email: request.Email, phone: request.Phone, address: request.Address);
        db.CompanySet.Add(company);
        await db.SaveChangesAsync(ct);

        return TypedResults.Created($"/api/companies/{company.Code}", ToDto(company));
    }

    private static async Task<Results<Ok<CompanyDto>, BadRequest<string>, NotFound>> Update(
        string code, UpdateCompanyRequest request, IScannerDbContext db, CancellationToken ct)
    {
        if (!Enum.TryParse<CompanyType>(request.Type, ignoreCase: true, out var type))
            return TypedResults.BadRequest($"Unknown company type '{request.Type}'.");

        var company = await db.CompanySet.FirstOrDefaultAsync(c => c.Code == code, ct);
        if (company is null) return TypedResults.NotFound();

        // The code is the key other tables point at, so it cannot be changed here.
        if (!string.Equals(request.Code.Trim(), company.Code, StringComparison.OrdinalIgnoreCase))
            return TypedResults.BadRequest("The company code cannot be changed.");

        company.Update(code: company.Code, name: request.Name, type: type, email: request.Email, phone: request.Phone, address: request.Address);
        await db.SaveChangesAsync(ct);

        return TypedResults.Ok(ToDto(company));
    }

    private static async Task<Results<NoContent, NotFound>> Deactivate(
        string code, IScannerDbContext db, CancellationToken ct)
    {
        var company = await db.CompanySet.FirstOrDefaultAsync(c => c.Code == code, ct);
        if (company is null) return TypedResults.NotFound();

        await db.SaveChangesAsync(ct);

        return TypedResults.NoContent();
    }


    private static CompanyDto ToDto(Company c) =>
        new(c.Code, c.Name, c.Type.ToString(), c.CreatedAt, c.Email, c.Phone, c.Address);
}
