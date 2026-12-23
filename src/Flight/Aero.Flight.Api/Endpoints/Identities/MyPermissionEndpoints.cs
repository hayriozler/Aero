using System.Security.Claims;
using Aero.Shared.Application.Services;
using Aero.Shared.WebUtilities;

namespace Aero.Flight.Api.Endpoints.Identities;

public static class MyPermissionEndpoints
{
    public static IEndpointRouteBuilder MapMyPermissionEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/me/permissions", async (
            IUserPermissionService permissions,
            HttpContext ctx,
            CancellationToken ct) =>
        {
            var roles = ctx.User.FindAll(ClaimTypes.Role).Select(c => c.Value).ToList();
            var granted = await permissions.GetPermissionsAsync(roles, ct);
            return ApiResult.Ok(ctx, granted.Order().ToList());
        }).RequireAuthorization();

        return app;
    }
}
