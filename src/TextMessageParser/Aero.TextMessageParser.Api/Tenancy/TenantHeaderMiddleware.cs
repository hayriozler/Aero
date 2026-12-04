using Aero.Shared.Application.Tenancy;
using Aero.Shared.Domain;
using Microsoft.AspNetCore.Authorization;

namespace Aero.TextMessageParser.Api.Tenancy;

internal sealed class RequiresTenantMetadata
{
    public static readonly RequiresTenantMetadata Instance = new();
}

internal static class TenantEndpointConventions
{
    public static TBuilder RequireTenant<TBuilder>(this TBuilder builder) where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(RequiresTenantMetadata.Instance);
}

// Pins the request to a tenant, for endpoints marked with RequireTenant(). Runs after authentication:
// - a signed-in caller works on the tenant in its token; an X-Tenant-Id header naming another tenant is refused;
// - an anonymous endpoint (the client-token request) names the tenant in the X-Tenant-Id header;
// - any other anonymous request is passed on, and authorization answers it with 401.
internal sealed class TenantHeaderMiddleware(RequestDelegate next, ILogger<TenantHeaderMiddleware> logger)
{
    public const string TenantHeader = "X-Tenant-Id";
    public const string TenantClaim = "tenant";

    public async Task InvokeAsync(HttpContext context, ITenantStore store, ITenantContext tenantContext)
    {
        var endpoint = context.GetEndpoint();
        if (endpoint?.Metadata.GetMetadata<RequiresTenantMetadata>() is null)
        {
            await next(context);
            return;
        }

        var header = context.Request.Headers[TenantHeader].ToString();
        string tenantId;
        if (context.User.Identity?.IsAuthenticated == true)
        {
            tenantId = context.User.FindFirst(TenantClaim)?.Value ?? string.Empty;
            if (header.Length > 0 && !string.Equals(header, tenantId, StringComparison.OrdinalIgnoreCase))
            {
                logger.LogWarning("Rejected {Method} {Path}: token for tenant {TokenTenant}, header names {HeaderTenant}",
                    context.Request.Method, context.Request.Path, tenantId, header);
                await WriteProblemAsync(context, StatusCodes.Status403Forbidden, "Wrong tenant", "The token was issued for another tenant.");
                return;
            }
        }
        else if (endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null)
        {
            tenantId = header;
        }
        else
        {
            await next(context);
            return;
        }

        if (string.IsNullOrWhiteSpace(tenantId))
        {
            logger.LogWarning("Rejected {Method} {Path}: no {Header} header", context.Request.Method, context.Request.Path, TenantHeader);
            await WriteProblemAsync(context, StatusCodes.Status400BadRequest, "Tenant is missing", $"The {TenantHeader} header is required.");
            return;
        }

        var tenant = await store.FindAsync(tenantId, context.RequestAborted);
        if (tenant is null || !tenant.IsActive)
        {
            logger.LogWarning("Rejected {Method} {Path}: tenant {TenantId} not found or inactive", context.Request.Method, context.Request.Path, tenantId);
            await WriteProblemAsync(context, StatusCodes.Status404NotFound, "Tenant not found", $"Tenant '{tenantId}' not found.");
            return;
        }

        tenantContext.Set(tenant);
        if (tenantContext.GetSettingValue(TenantInterfaceSettingConst.TextParserConnectionStringKey) is null)
        {
            logger.LogWarning("Rejected {Method} {Path}: tenant {TenantId} has no text parser database", context.Request.Method, context.Request.Path, tenant.Id);
            await WriteProblemAsync(context, StatusCodes.Status404NotFound, "Tenant not found", $"Tenant '{tenantId}' does not use the text message parser.");
            return;
        }

        using var tenantScope = logger.BeginTenantScope(tenant.Id);
        logger.LogDebug("{Method} {Path} runs for tenant {TenantId}", context.Request.Method, context.Request.Path, tenant.Id);
        await next(context);
    }

    private static Task WriteProblemAsync(HttpContext context, int statusCode, string title, string detail) =>
        Results.Problem(statusCode: statusCode, title: title, detail: detail).ExecuteAsync(context);
}
