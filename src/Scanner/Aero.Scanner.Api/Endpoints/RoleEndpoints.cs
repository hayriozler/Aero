using Aero.Scanner.Contracts.Consts;
using Aero.Shared.Domain.Identity;
using Aero.Shared.WebUtilities.EndPoints;

namespace Aero.Scanner.Api.Endpoints;

public static class RoleEndpoints
{
    // Ramp supervisors read the roles; only airport operators change them.
    public static IEndpointRouteBuilder MapRoleEndpoints(this IEndpointRouteBuilder app) =>
        app.MapIdentityRoleEndpoints(new(
            Permissions.All, ScannerPolicies.AirportOrRamp, ScannerPolicies.AirportOperator, ScannerPolicies.AirportOperator, ScannerPolicies.AirportOperator, ServeHistory: false));
}
