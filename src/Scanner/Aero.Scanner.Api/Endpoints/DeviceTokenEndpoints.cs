using Aero.Scanner.Application.Interfaces;
using Aero.Scanner.Contracts.Consts;
using Aero.Scanner.Contracts.Dtos;
using Aero.Scanner.Contracts.Requests;
using Aero.Shared.Application.Services;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Domain;
using Aero.Shared.Domain.Identity;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Aero.Scanner.Api.Endpoints;

/// <summary>
/// Handhelds do not sign in with a user. A registered device proves itself with its device id and the tenant's device key
/// (the <c>DeviceKey</c> setting, stored as a hash) and gets a token for the company it is assigned to, so the company
/// scoping of every query works as for a user of that company. Mapped under /api/auth, so the tenant comes from the
/// X-Tenant-Id header.
/// </summary>
public static class DeviceTokenEndpoints
{
    public static IEndpointRouteBuilder MapDeviceTokenEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/auth/device-token", DeviceToken)
            .AllowAnonymous()
            .WithName("DeviceToken")
            .Produces<DeviceTokenResponse>()
            .ProducesProblem(401);

        // The handheld asks before it closes the app: the typed password is checked against the ExitPassword setting.
        app.MapPost("/api/hht/exit-check", CheckExitPassword)
            .RequireAuthorization(ScannerPolicies.AnyRole)
            .WithName("CheckHhtExitPassword")
            .Produces(204)
            .ProducesProblem(403);
        return app;
    }

    private static async Task<Results<Ok<DeviceTokenResponse>, UnauthorizedHttpResult>> DeviceToken(
        DeviceTokenRequest request,
        IScannerDbContext db,
        IPasswordHasherService hasher,
        IJwtTokenService jwtTokenService,
        ITenantContext tenantContext,
        IOptions<JwtOptions> jwt,
        ILogger<DeviceTokenRequest> logger,
        CancellationToken ct)
    {
        var deviceId = request.DeviceId?.Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(deviceId) || string.IsNullOrEmpty(request.DeviceKey))
            return TypedResults.Unauthorized();

        var keyHash = await db.SystemConfigurationSet.AsNoTracking()
            .Where(s => s.Key == ScannerSettingKeys.DeviceKey)
            .Select(s => s.Value)
            .FirstOrDefaultAsync(ct);

        var device = await db.HandheldTerminalSet
            .AsNoTracking()
            .Include(h => h.AssignedCompany)
            .FirstOrDefaultAsync(h => h.DeviceId == deviceId, ct);

        // A wrong key, an unknown device, or a device without a company has no data it may see.
        if (string.IsNullOrEmpty(keyHash) || !hasher.Verify(request.DeviceKey, keyHash)
            || device?.AssignedCompany is not { } company)
        {
            logger.LogWarning("Device token refused for {DeviceId}: wrong key, not registered or not assigned to a company", deviceId);
            return TypedResults.Unauthorized();
        }

        var principal = User.Create(device.DeviceId, passwordHash: string.Empty, realName: device.Name);
        principal.AssignRole(SystemDefinedRoles.BaggageAgent);

        var settings = jwt.Value;
        var (token, expiresAt) = jwtTokenService.GenerateToken(new JwtOptions
        {
            Key = settings.Key,
            Issuer = settings.Issuer,
            Audience = settings.Audience,
            ExpiryMinutes = settings.ExpiryMinutes,
            TenantId = tenantContext.TenantId,
            User = principal,
            ExtraClaims = new Dictionary<string, string>
            {
                [ScannerClaimTypes.CompanyType] = company.Type.ToString(),
                [ScannerClaimTypes.CompanyCode] = company.Code,
                [ScannerClaimTypes.CompanyName] = company.Name,
                [ScannerClaimTypes.DisplayName] = device.Name,
                ["device_id"] = device.DeviceId
            }
        });

        return TypedResults.Ok(new DeviceTokenResponse(token, expiresAt, device.Name, company.Code));
    }


    private static async Task<Results<NoContent, ForbidHttpResult>> CheckExitPassword(
        ExitCheckRequest request, IScannerDbContext db, IPasswordHasherService hasher, CancellationToken ct)
    {
        var stored = await db.SystemConfigurationSet.AsNoTracking()
            .Where(s => s.Key == ScannerSettingKeys.ExitPassword)
            .Select(s => s.Value)
            .FirstOrDefaultAsync(ct);

        if (!string.IsNullOrEmpty(stored) && !string.IsNullOrEmpty(request.Password) && hasher.Verify(request.Password, stored))
            return TypedResults.NoContent();

        // Slows a guessing loop down; a person typing a wrong password does not notice half a second.
        await Task.Delay(500, ct);
        return TypedResults.Forbid();
    }
}
