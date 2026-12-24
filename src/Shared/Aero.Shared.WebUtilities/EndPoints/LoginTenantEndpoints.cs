using Aero.Shared.Application.Tenancy;
using Aero.Shared.Contracts.Tenancy;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Aero.Shared.WebUtilities.EndPoints;

public static class LoginTenantEndpoints
{
    // Anonymous on purpose: the login screen needs it before anyone is signed in. Only id and name of active tenants leave.
    public static IEndpointRouteBuilder MapLoginTenantEndpoint(this IEndpointRouteBuilder app, string prefix = "/api/auth")
    {
        app.MapGroup(prefix)
            .MapGet("/tenants", async (HttpContext ctx, ITenantStore store, CancellationToken ct) =>
            {
                var active = await store.GetActiveTenantsAsync(ct);
                var tenants = active.OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
                    .Select(t => new LoginTenant(t.Id, t.Name)).ToList();
                return ApiResult.Ok(ctx, tenants);
            })
            .WithName("LoginTenants")
            .AllowAnonymous();

        return app;
    }
}
