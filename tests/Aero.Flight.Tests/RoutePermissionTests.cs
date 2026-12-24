using Aero.Flight.Api.Endpoints.Flights;
using Aero.Flight.Application;
using Aero.Flight.Application.Rules;
using Aero.Flight.Domain.Identity;
using Aero.Shared.Application.Validators.Logins;
using FluentValidation;
using Aero.Flight.Api.Endpoints.Identities;
using Aero.Flight.Api.Endpoints.Metadatas;
using Aero.Flight.Api.Endpoints.Resources;
using Aero.Flight.Api.Endpoints.Rules;
using Aero.Flight.Api.Endpoints.SeasonalFlightSchedules;
using Aero.Flight.Api.Endpoints.Settings;
using Aero.Shared.WebUtilities.EndPoints;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Aero.Flight.Tests;

/// <summary>Every Flight route is guarded by the permission of its own action: GET view, POST create, PUT update, DELETE delete.</summary>
public class RoutePermissionTests
{
    private static List<(string Method, string Path, string[] Policies)> Routes()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Services.AddFlightApplication();
        builder.Services.AddSingleton(typeof(Aero.Shared.Application.Tenancy.ITimezoneCatalog), _ => throw new NotSupportedException());
        builder.Services.AddValidatorsFromAssembly(typeof(RuleRequestValidator).Assembly, includeInternalTypes: true);
        builder.Services.AddValidatorsFromAssemblyContaining<LoginCommandValidator>();
        var app = builder.Build();
        app.MapIdentityUserEndpoints();
        app.MapRoleEndpoints();
        app.MapMetadataEndpoints();
        app.MapAirlineContactEndpoints();
        app.MapAirlineLogoEndpoints();
        app.MapAirportImageEndpoints();
        app.MapCompanyContactEndpoints();
        app.MapRuleEndpoints();
        app.MapSettingEndpoints();
        app.MapFlightEndpoints();
        app.MapFlightResourceEndpoints();
        app.MapFlightParkPositionEndpoints();
        app.MapFlightCodeShareEndpoints();
        app.MapFlightDelayEndpoints();
        app.MapFlightMovementMessageEndpoints();
        app.MapSeasonalFlightScheduleEndpoints();
        app.MapFlightServiceEndpoints();
        app.MapFlightFieldEndpoints();
        app.MapResourceEndpoints();

        return ((IEndpointRouteBuilder)app).DataSources.SelectMany(d => d.Endpoints).OfType<RouteEndpoint>()
            .SelectMany(e => (e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? []).Select(m => (
                m,
                e.RoutePattern.RawText ?? "",
                e.Metadata.GetOrderedMetadata<IAuthorizeData>().Select(a => a.Policy).OfType<string>().ToArray())))
            .ToList();
    }

    private static bool ChangesAnExistingRecord(string method, string path) =>
        path.Contains("/link", StringComparison.OrdinalIgnoreCase)
        || path.Contains("/unlink", StringComparison.OrdinalIgnoreCase)
        || (path.StartsWith("/api/users/", StringComparison.OrdinalIgnoreCase) && path.Contains("/roles", StringComparison.OrdinalIgnoreCase)
            && !path.EndsWith("/roles", StringComparison.OrdinalIgnoreCase) && method == "DELETE")
        || (path.StartsWith("/api/users/", StringComparison.OrdinalIgnoreCase) && path.EndsWith("/roles", StringComparison.OrdinalIgnoreCase));

    private static string Action(string method, string path) =>
        method switch
        {
            "GET" => "view",
            "PUT" or "PATCH" => "update",
            "DELETE" => ChangesAnExistingRecord(method, path) ? "update" : "delete",
            _ => ChangesAnExistingRecord(method, path) ? "update" : "create",
        };

    [Fact]
    public void Every_route_that_needs_a_permission_asks_for_the_permission_of_its_action()
    {
        var wrong = new List<string>();
        foreach (var (method, path, policies) in Routes())
        {
            if (policies.Length == 0)
                continue;
            var expected = Action(method, path);
            if (!policies.Any(p => p.EndsWith("." + expected, StringComparison.OrdinalIgnoreCase)))
                wrong.Add($"{method} {path}: {string.Join(",", policies)} (wanted *.{expected})");
        }

        Assert.Empty(wrong);
    }

    [Fact]
    public void No_route_asks_for_a_write_or_manage_permission()
    {
        var old = Routes().SelectMany(r => r.Policies)
            .Where(p => p.EndsWith(".write", StringComparison.OrdinalIgnoreCase) || p.EndsWith(".manage", StringComparison.OrdinalIgnoreCase))
            .Distinct().ToList();
        Assert.Empty(old);
    }

    [Fact]
    public void The_seeded_read_only_user_can_not_reach_any_route_that_changes_data()
    {
        // The codes of the seeded ViewAll role.
        string[] viewer = [FlightPermissions.MetadataView, FlightPermissions.FlightView, FlightPermissions.SeasonalFlightScheduleView, FlightPermissions.RuleView];
        var open = Routes()
            .Where(r => r.Method != "GET" && r.Policies.Length > 0 && r.Policies.All(p => viewer.Contains(p, StringComparer.OrdinalIgnoreCase)))
            .Select(r => $"{r.Method} {r.Path}")
            .ToList();

        Assert.Empty(open);
    }

    [Fact]
    public void The_routes_are_found()
    {
        var routes = Routes();
        Assert.Contains(routes, r => r.Method == "POST" && r.Path == "/api/flights/arrivals");
        Assert.Contains(routes, r => r.Method == "DELETE" && r.Path == "/api/rules/{id:int}");
        Assert.Contains(routes, r => r.Method == "GET" && r.Path == "/api/settings/");
    }
}
