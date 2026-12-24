using Aero.Flight.Domain.Identity;
using Aero.Shared.Domain.Identity;
using Aero.Shared.WebUtilities.EndPoints;

namespace Aero.Flight.Api.Endpoints.Identities;

public static class RoleEndpoints
{
    public static IEndpointRouteBuilder MapRoleEndpoints(this IEndpointRouteBuilder app) =>
        app.MapIdentityRoleEndpoints(new(
            Permissions.All.Concat(FlightPermissions.All), Permissions.RoleView, Permissions.RoleCreate, Permissions.RoleUpdate, Permissions.RoleDelete, ServeHistory: true));
}
