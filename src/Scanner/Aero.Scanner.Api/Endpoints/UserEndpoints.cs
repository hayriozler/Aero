using Aero.Scanner.Api.Extensions;
using Aero.Scanner.Application.Interfaces;
using Aero.Scanner.Contracts.Consts;
using Aero.Scanner.Contracts.Dtos;
using Aero.Scanner.Contracts.Requests;
using Aero.Scanner.Domain.Aggregates.Users;
using Aero.Shared.Application;
using Aero.Shared.Application.Queries.Audits;
using Aero.Shared.Application.Services;
using Aero.Shared.Contracts.Requests;
using Aero.Shared.Contracts.Responses;
using Aero.Shared.Domain.Identity;
using Aero.Shared.WebUtilities;
using Aero.Shared.WebUtilities.Validations;
using Microsoft.EntityFrameworkCore;

namespace Aero.Scanner.Api.Endpoints;

// A Scanner user is a Shared identity User plus a ScannerUserProfile (company, display name).
// Login, refresh, change-password and logout are the Shared /api/auth endpoints.
// Results are wrapped in ApiResponse<T>, like the other identity endpoints.
public static class UserEndpoints
{
    public static IEndpointRouteBuilder MapUserEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/users").WithTags("Users")
            .RequireAuthorization(ScannerPolicies.AirportOrRamp);

        group.MapGet("/", GetAll).WithName("GetAllUsers");
        group.MapGet("/{id:int}", GetById).WithName("GetUserById");

        group.MapPost("/", Create)
            .WithName("CreateUser")
            .AddEndpointFilter<EndPointValidationFilter<ScannerCreateUserRequest>>();

        group.MapPut("/{id:int}", Update)
            .WithName("UpdateUser")
            .AddEndpointFilter<EndPointValidationFilter<ScannerUpdateUserRequest>>();

        group.MapDelete("/{id:int}", Deactivate).WithName("DeactivateUser")
            .RequireAuthorization(ScannerPolicies.AirportOperator);

        group.MapPost("/{id:int}/reset-password", ResetPassword)
            .WithName("AdminResetPassword")
            .AddEndpointFilter<EndPointValidationFilter<AdminResetPasswordRequest>>();

        group.MapGet("/{id:int}/audit", async (
            int id,
            IQueryHandler<AuditQuery<User>, IReadOnlyList<AuditEntryResponse>> handler,
            IScannerDbContext db,
            HttpContext ctx,
            CancellationToken ct) =>
        {
            if (!await IsVisibleAsync(id, ctx, db, ct))
                return ApiResult.NotFound(ctx, "USER_NOT_FOUND", $"User {id} not found.");
            return ApiResult.Ok(ctx, await handler.HandleAsync(new AuditQuery<User>(id.ToString()), ct));
        }).WithName("GetUserAudit");

        return app;
    }

    // Handling agents only see users of their own company. Users without a profile are visible to airport operators only.
    private static async Task<bool> IsVisibleAsync(int userId, HttpContext ctx, IScannerDbContext db, CancellationToken ct)
    {
        var (callerCompanyCode, isAirport) = ctx.GetCompanyContext();
        if (isAirport)
            return await db.UserSet.AnyAsync(u => u.Id == userId, ct);
        return await db.UserProfileSet.AnyAsync(p => p.UserId == userId && p.CompanyCode == callerCompanyCode, ct);
    }

    private static async Task<List<ScannerUserDto>> LoadDtosAsync(
        IScannerDbContext db, HttpContext ctx, int? id, CancellationToken ct)
    {
        var (callerCompanyCode, isAirport) = ctx.GetCompanyContext();

        var users = db.UserSet.AsNoTracking().Include(u => u.Roles).AsQueryable();
        if (id is not null)
            users = users.Where(u => u.Id == id);

        var list = await users.OrderBy(u => u.Username).ToListAsync(ct);
        var ids = list.Select(u => u.Id).ToList();
        var profiles = await db.UserProfileSet.AsNoTracking()
            .Include(p => p.Company)
            .Where(p => ids.Contains(p.UserId))
            .ToDictionaryAsync(p => p.UserId, ct);

        return
        [
            .. list
                .Select(u => ToDto(u, profiles.GetValueOrDefault(u.Id)))
                .Where(d => isAirport || d.CompanyCode == callerCompanyCode)
        ];
    }

    private static async Task<IResult> GetAll(HttpContext ctx, IScannerDbContext db, CancellationToken ct) =>
        ApiResult.Ok(ctx, (IReadOnlyList<ScannerUserDto>)await LoadDtosAsync(db, ctx, null, ct));

    private static async Task<IResult> GetById(int id, HttpContext ctx, IScannerDbContext db, CancellationToken ct)
    {
        var dto = (await LoadDtosAsync(db, ctx, id, ct)).FirstOrDefault();
        return dto is null
            ? ApiResult.NotFound(ctx, "USER_NOT_FOUND", $"User {id} not found.")
            : ApiResult.Ok(ctx, dto);
    }

    private static async Task<IResult> Create(
        ScannerCreateUserRequest request,
        HttpContext ctx,
        IScannerDbContext db,
        IPasswordHasherService hasher,
        CancellationToken ct)
    {
        var (callerCompanyCode, isAirport) = ctx.GetCompanyContext();

        // Handling agents can only create users in their own company
        var requestedCompany = request.CompanyCode.Trim();
        if (!isAirport && !string.Equals(requestedCompany, callerCompanyCode, StringComparison.OrdinalIgnoreCase))
            return ApiResult.BadRequest(ctx, "COMPANY_FORBIDDEN", "You can only create users for your own company.");

        var company = await db.CompanySet.FirstOrDefaultAsync(c => c.Code == requestedCompany, ct);
        if (company is null)
            return ApiResult.BadRequest(ctx, "COMPANY_NOT_FOUND", "Company not found.");

        var roleError = await ValidateRolesAsync(request.RoleNames, isAirport, db, ct);
        if (roleError is not null)
            return ApiResult.BadRequest(ctx, "ROLE_INVALID", roleError);

        var username = request.Username.Trim();
        if (await db.UserSet.AnyAsync(u => u.Username == username, ct))
            return ApiResult.Conflict(ctx, "USERNAME_TAKEN", $"Username '{username}' is already taken.");

        var user = User.Create(username, hasher.Hash(request.Password), request.DisplayName.Trim());
        foreach (var roleName in request.RoleNames.Distinct())
            user.AssignRole(roleName);
        db.UserSet.Add(user);
        await db.SaveChangesAsync(ct);

        // The profile needs the generated user id. Without a profile the user has no company claims and every
        // company-scoped policy denies it, so a failure here is safe.
        db.UserProfileSet.Add(ScannerUserProfile.Create(user.Id, company.Code, request.DisplayName));
        await db.SaveChangesAsync(ct);

        var dto = (await LoadDtosAsync(db, ctx, user.Id, ct)).First();
        return ApiResult.Created(ctx, dto, $"/api/users/{user.Id}");
    }

    private static async Task<IResult> Update(
        int id,
        ScannerUpdateUserRequest request,
        HttpContext ctx,
        IScannerDbContext db,
        CancellationToken ct)
    {
        var (callerCompanyCode, isAirport) = ctx.GetCompanyContext();

        var user = await db.UserSet.Include(u => u.Roles).FirstOrDefaultAsync(u => u.Id == id, ct);
        var profile = await db.UserProfileSet.FirstOrDefaultAsync(p => p.UserId == id, ct);

        // Handling agents can only edit users of their own company; other users do not exist for them.
        if (user is null || (!isAirport && profile?.CompanyCode != callerCompanyCode))
            return ApiResult.NotFound(ctx, "USER_NOT_FOUND", $"User {id} not found.");

        if (user.IsBuiltInAdmin && !user.Roles.Select(r => r.RoleName).ToHashSet().SetEquals(request.RoleNames))
            return ApiResult.Conflict(ctx, "USER_PROTECTED", "The admin user is protected and its roles cannot be changed.");

        var roleError = await ValidateRolesAsync(request.RoleNames, isAirport, db, ct);
        if (roleError is not null)
            return ApiResult.BadRequest(ctx, "ROLE_INVALID", roleError);

        // Only airport operators can move a user to another company.
        var companyCode = profile?.CompanyCode ?? string.Empty;
        if (isAirport && !string.IsNullOrWhiteSpace(request.CompanyCode))
        {
            companyCode = request.CompanyCode.Trim();
            if (!await db.CompanySet.AnyAsync(c => c.Code == companyCode, ct))
                return ApiResult.BadRequest(ctx, "COMPANY_NOT_FOUND", "Company not found.");
        }
        if (string.IsNullOrEmpty(companyCode))
            return ApiResult.BadRequest(ctx, "COMPANY_REQUIRED", "The user has no company; a company code is required.");

        user.UpdateProfile(request.DisplayName.Trim());
        if (profile is null)
            db.UserProfileSet.Add(ScannerUserProfile.Create(user.Id, companyCode, request.DisplayName));
        else
            profile.Update(companyCode, request.DisplayName);

        var wanted = request.RoleNames.Distinct().ToHashSet();
        foreach (var existing in user.Roles.Where(r => !wanted.Contains(r.RoleName)).ToList())
            user.RemoveRole(existing.RoleName);
        foreach (var roleName in wanted)
            user.AssignRole(roleName);
        await db.SaveChangesAsync(ct);

        var dto = (await LoadDtosAsync(db, ctx, id, ct)).First();
        return ApiResult.Ok(ctx, dto);
    }

    // Soft delete: the user can no longer log in and every refresh token is revoked.
    private static async Task<IResult> Deactivate(
        int id, HttpContext ctx, IScannerDbContext db, IRefreshTokenRevoker revoker, CancellationToken ct)
    {
        if (!await IsVisibleAsync(id, ctx, db, ct))
            return ApiResult.NotFound(ctx, "USER_NOT_FOUND", $"User {id} not found.");

        var user = await db.UserSet.FirstAsync(u => u.Id == id, ct);
        if (user.IsBuiltInAdmin)
            return ApiResult.Conflict(ctx, "USER_PROTECTED", "The default admin user cannot be deactivated.");

        user.Deactivate();
        await revoker.RevokeAllAsync(id, ct);
        await db.SaveChangesAsync(ct);

        return ApiResult.NoContent(ctx);
    }

    private static async Task<IResult> ResetPassword(
        int id,
        AdminResetPasswordRequest request,
        HttpContext ctx,
        IScannerDbContext db,
        IPasswordHasherService hasher,
        IRefreshTokenRevoker revoker,
        CancellationToken ct)
    {
        if (!await IsVisibleAsync(id, ctx, db, ct))
            return ApiResult.NotFound(ctx, "USER_NOT_FOUND", $"User {id} not found.");

        var user = await db.UserSet.FirstAsync(u => u.Id == id, ct);
        var result = user.UpdatePassword(hasher.Hash(request.NewPassword));
        if (result.IsFailure)
            return ApiResult.BadRequest(ctx, "PASSWORD_INVALID", result.Error!);
        await revoker.RevokeAllAsync(id, ct);
        await db.SaveChangesAsync(ct);

        return ApiResult.NoContent(ctx);
    }

    private static async Task<string?> ValidateRolesAsync(
        IEnumerable<string> roleNames, bool callerIsAirport, IScannerDbContext db, CancellationToken ct)
    {
        var names = roleNames.Distinct().ToList();
        if (names.Count == 0)
            return null;

        // Only airport operators can hand out the admin role.
        if (!callerIsAirport && names.Contains(SystemDefinedRoles.Admin))
            return "Only airport operators can assign the admin role.";

        var known = await db.RoleSet.Where(r => names.Contains(r.Id)).Select(r => r.Id).ToListAsync(ct);
        var unknown = names.Except(known).ToList();
        return unknown.Count == 0 ? null : $"Unknown role(s): {string.Join(", ", unknown)}.";
    }

    private static ScannerUserDto ToDto(User u, ScannerUserProfile? p) => new(
        u.Id,
        u.Username,
        p?.DisplayName ?? u.RealName ?? u.Username,
        [.. u.Roles.Select(r => r.RoleName)],
        p?.CompanyCode ?? string.Empty,
        p?.Company?.Name ?? string.Empty,
        p?.Company?.Type.ToString() ?? string.Empty,
        u.IsActive,
        u.LastLoginAt);
}
