using System.Security.Claims;
using Microsoft.AspNetCore.Http;

namespace Aero.Shared.Infrastructure.Persistence;

/// <summary>Who audit fields and audit rows name: the request's user, or "system" for background work.</summary>
public static class AuditUser
{
    public static string Name(HttpContext? context) =>
        context?.User.FindFirst(ClaimTypes.Name)?.Value
        ?? context?.User.FindFirst("unique_name")?.Value
        ?? "system";
}
