using Microsoft.Extensions.Logging;

namespace Aero.Shared.Application.Tenancy;

public static class TenantLoggingExtensions
{
    // Every log written inside the scope, EF Core commands included, carries the tenant: "=> Tenant ayt" on the console
    // and a TenantId attribute in OpenTelemetry.
    public static IDisposable? BeginTenantScope(this ILogger logger, string tenantId) =>
        logger.BeginScope("Tenant {TenantId}", tenantId);
}
