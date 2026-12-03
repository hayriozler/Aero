using Aero.Shared.Application.Tenancy;
using Aero.Shared.Domain;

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

// Pins the request to the tenant named in the X-Tenant-Id header, for endpoints marked with RequireTenant().
internal sealed class TenantHeaderMiddleware(RequestDelegate next, ILogger<TenantHeaderMiddleware> logger)
{
    public const string TenantHeader = "X-Tenant-Id";

    public async Task InvokeAsync(HttpContext context, ITenantStore store, ITenantContext tenantContext)
    {
        if (context.GetEndpoint()?.Metadata.GetMetadata<RequiresTenantMetadata>() is null)
        {
            await next(context);
            return;
        }

        var tenantId = context.Request.Headers[TenantHeader].ToString();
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

        using var tenantScope = logger.BeginScope(new Dictionary<string, object> { ["TenantId"] = tenant.Id });
        logger.LogDebug("{Method} {Path} runs for tenant {TenantId}", context.Request.Method, context.Request.Path, tenant.Id);
        await next(context);
    }

    private static Task WriteProblemAsync(HttpContext context, int statusCode, string title, string detail) =>
        Results.Problem(statusCode: statusCode, title: title, detail: detail).ExecuteAsync(context);
}
