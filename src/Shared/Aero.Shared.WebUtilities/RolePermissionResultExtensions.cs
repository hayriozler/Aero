using Aero.Shared.Domain.Enums;
using Microsoft.AspNetCore.Http;

namespace Aero.Shared.WebUtilities;

public static class RolePermissionResultExtensions
{
    /// <summary>Maps the outcome of setting a role's permissions to the API response used by every host.</summary>
    public static IResult ToApiResult(this SetRolePermissionsResult result, HttpContext ctx, string roleName) => result.Status switch
    {
        SetRolePermissionsStatus.RoleNotFound => ApiResult.NotFound(ctx, "ROLE_NOT_FOUND", $"Role {roleName} not found."),
        SetRolePermissionsStatus.Protected => ApiResult.Conflict(ctx, "ROLE_PROTECTED", "The Admin role's permissions cannot be changed."),
        SetRolePermissionsStatus.UnknownPermissions => ApiResult.BadRequest(
            ctx, "UNKNOWN_PERMISSION", $"Unknown permission codes: {string.Join(", ", result.UnknownCodes ?? [])}."),
        _ => ApiResult.NoContent(ctx),
    };
}
