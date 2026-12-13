using System.Globalization;
using Aero.Scanner.Api.Extensions;
using Aero.Scanner.Application.Interfaces;
using Aero.Scanner.Contracts.Consts;
using Aero.Scanner.Domain.Aggregates.Companies;
using Aero.Scanner.Domain.Aggregates.Flights;
using Aero.Scanner.Domain.Aggregates.HHTs;
using Aero.Scanner.Domain.Aggregates.Mappings;
using Aero.Scanner.Domain.Aggregates.Containers;
using Aero.Scanner.Domain.Aggregates.HandlingContracts;
using Aero.Scanner.Domain.Security;
using Aero.Shared.Domain.Identity;
using Aero.Shared.WebUtilities.EndPoints;
using Microsoft.EntityFrameworkCore;

namespace Aero.Scanner.Api.Endpoints;

public static class AuditHistoryEndpoints
{
    /// <summary>
    /// The change history the web pages show, each with the policy of its page. Without the administrator role the history of
    /// a flight, user or terminal is only that of a record of the caller's company, so a deleted record has none. Settings,
    /// roles and everything else are not served.
    /// </summary>
    public static IEndpointRouteBuilder MapScannerAuditEndpoints(this IEndpointRouteBuilder app) =>
        app.MapAuditEndpoints(
            new(typeof(Company), ScannerPolicies.AirportOperator),
            new(typeof(AirlineHandlingContract), ScannerPolicies.AirportOperator),
            new(typeof(User), ScannerPolicies.AirportOrRamp, OwnRecord((db, scope, id, ct) =>
                db.UserProfileSet.AnyAsync(p => p.UserId == id && p.CompanyCode == scope.CompanyCode, ct))),
            new(typeof(HandheldTerminal), ScannerPolicies.AirportOrRamp, OwnRecord((db, scope, id, ct) =>
                db.HandheldTerminalSet.AnyAsync(h => h.Id == id && h.AssignedCompanyCode == scope.CompanyCode, ct))),
            new(typeof(DepartureFlight), ScannerPolicies.AnyRole, OwnRecord((db, scope, id, ct) =>
                db.DepartureFlightSet.OwnedBy(scope).AnyAsync(f => f.Id == id, ct))),
            new(typeof(ArrivalFlight), ScannerPolicies.AnyRole, OwnRecord((db, scope, id, ct) =>
                db.ArrivalFlightSet.OwnedBy(scope).AnyAsync(f => f.Id == id, ct))),
            new(typeof(AirlineClassMap), ScannerPolicies.AnyRole),
            new(typeof(ArrivalDayOffset), ScannerPolicies.AnyRole),
            new(typeof(ContainerType), ScannerPolicies.AnyRole),
            new(typeof(ContainerTypeClass), ScannerPolicies.AnyRole),
            new(typeof(FlightStatusMap), ScannerPolicies.AnyRole),
            new(typeof(ResourceStatusMap), ScannerPolicies.AnyRole));

    private static Func<HttpContext, string, CancellationToken, Task<bool>> OwnRecord(
        Func<IScannerDbContext, CompanyScope, int, CancellationToken, Task<bool>> exists) =>
        async (http, primaryKey, ct) =>
        {
            if (http.User.IsInRole(SystemDefinedRoles.Admin)) return true;

            var scope = http.GetCompanyScope();
            return !scope.DeniesAll
                && ReadId(primaryKey) is { } id
                && await exists(http.RequestServices.GetRequiredService<IScannerDbContext>(), scope, id, ct);
        };

    // Only the form the pages send, {"Id":5}: the database compares the key as JSON, so no other spelling may reach it.
    private static int? ReadId(string primaryKey)
    {
        const string start = "{\"Id\":";
        return primaryKey.StartsWith(start, StringComparison.Ordinal) && primaryKey.EndsWith('}')
            && int.TryParse(primaryKey.AsSpan(start.Length, primaryKey.Length - start.Length - 1), NumberStyles.None,
                CultureInfo.InvariantCulture, out var id)
            ? id
            : null;
    }
}
