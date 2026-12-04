using Aero.Shared.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using System.Security.Claims;

namespace Aero.Shared.Infrastructure.Authorization;

// Every authorization check constructs all handlers, including a Blazor page for an anonymous user whose scope has no
// tenant yet. The permission service needs the tenant's database, so it is resolved only when a permission is checked.
public sealed class PermissionAuthorizationHandler(IServiceProvider services)
    : AuthorizationHandler<PermissionRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        var roles = context.User.FindAll(ClaimTypes.Role).Select(c => c.Value).ToList();
        if (roles.Count == 0)
            return;

        var permissions = services.GetRequiredService<IUserPermissionService>();
        var granted = await permissions.GetPermissionsAsync(roles, CancellationToken.None);
        if (granted.Contains(requirement.Code))
            context.Succeed(requirement);
    }
}
