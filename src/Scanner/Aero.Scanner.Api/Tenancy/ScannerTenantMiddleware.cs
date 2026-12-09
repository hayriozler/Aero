using Aero.Shared.Application.Tenancy;

namespace Aero.Scanner.Api.Tenancy;

// Pins the request to a tenant. Signed-in calls carry the "tenant" claim from the access token; the anonymous token
// calls (login, refresh, logout) name the tenant in the X-Tenant-Id header. Calls that need no tenant pass through.
public sealed class ScannerTenantMiddleware(RequestDelegate next, ILogger<ScannerTenantMiddleware> logger)
{
    public const string TenantHeader = "X-Tenant-Id";
    private const string _tenantClaim = "tenant";

    public async Task InvokeAsync(HttpContext context, ITenantStore store, ScannerTenantResolver resolver)
    {
        var tenantId = context.User.FindFirst(_tenantClaim)?.Value;
        if (string.IsNullOrEmpty(tenantId) && context.Request.Path.StartsWithSegments("/api/auth"))
            tenantId = context.Request.Headers[TenantHeader].ToString();

        if (!string.IsNullOrEmpty(tenantId))
        {
            var tenant = await store.FindAsync(tenantId, context.RequestAborted);
            if (tenant is null || !tenant.IsActive)
            {
                logger.LogWarning("Rejected {Method} {Path}: tenant {TenantId} not found or inactive", context.Request.Method, context.Request.Path, tenantId);
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                await context.Response.WriteAsJsonAsync(new { error = $"Tenant '{tenantId}' not found." }, context.RequestAborted);
                return;
            }

            await resolver.ResolveAsync(tenant);
            using var tenantScope = logger.BeginTenantScope(tenant.Id);
            await next(context);
            return;
        }
        else if (context.Request.Path.StartsWithSegments("/api/auth/login")
                 || context.Request.Path.StartsWithSegments("/api/auth/refresh")
                 || context.Request.Path.StartsWithSegments("/api/auth/device-token"))
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsJsonAsync(new { error = $"The {TenantHeader} header is required." }, context.RequestAborted);
            return;
        }

        await next(context);
    }
}
