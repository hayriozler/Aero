namespace Aero.TextMessageParser.Api.Tenancy;

// Endpoints that work on one tenant's data. MapTenantEndpoints finds every implementation and maps it under
// RequiresTenantMetadata, so TenantHeaderMiddleware resolves the tenant before they run.
internal interface ITenantEndpoints
{
    void MapEndpoints(IEndpointRouteBuilder app);
}

internal static class TenantEndpointsExtensions
{
    public static IEndpointRouteBuilder MapTenantEndpoints(this IEndpointRouteBuilder app)
    {
        var tenantGroup = app.MapGroup(string.Empty).WithMetadata(RequiresTenantMetadata.Instance);
        var endpointTypes = typeof(ITenantEndpoints).Assembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(ITenantEndpoints).IsAssignableFrom(t));

        foreach (var type in endpointTypes)
        {
            if (Activator.CreateInstance(type) is ITenantEndpoints endpoints)
                endpoints.MapEndpoints(tenantGroup);
        }

        return app;
    }
}
