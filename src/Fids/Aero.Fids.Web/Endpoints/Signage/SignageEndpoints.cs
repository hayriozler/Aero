using Aero.Fids.Application.Signages;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Domain;

namespace Aero.Fids.Web.Endpoints.Signage;

// Anonymous signage screens name their tenant in the ?tenant= query (wwwroot/js/fids-signage.js).
public static class SignageEndpoints
{
    public static IEndpointRouteBuilder MapSignageEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/signage/active", async (string tenant, IPublicSignageReader reader, ITenantStore tenantStore, CancellationToken ct) =>
            await HasSignageAsync(tenantStore, tenant, ct)
                ? Results.Ok(await reader.GetActiveAsync(tenant, ct))
                : Results.NotFound());

        app.MapGet("/api/signage/{id:long}/image", async (long id, string tenant, IPublicSignageReader reader, ITenantStore tenantStore, HttpContext ctx, CancellationToken ct) =>
        {
            if (!await HasSignageAsync(tenantStore, tenant, ct))
                return Results.NotFound();

            var image = await reader.GetImageAsync(tenant, id, ct);
            if (image is null)
                return Results.NotFound();

            ctx.Response.Headers.CacheControl = "public, max-age=3600";
            return Results.File(image.Value.Data, image.Value.ContentType);
        });

        return app;
    }

    private static async Task<bool> HasSignageAsync(ITenantStore tenantStore, string tenantId, CancellationToken ct)
    {
        var tenant = await tenantStore.FindAsync(tenantId, ct);
        return tenant is { IsActive: true } && tenant.GetSettingValue(TenantInterfaceSettingConst.FidsConnectionStringKey) is not null;
    }
}
