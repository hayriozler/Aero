using System.Net;
using System.Text.Json;
using Aero.Scanner.Api.Endpoints;
using Aero.Scanner.Api.Extensions;
using Aero.Scanner.Contracts.Consts;
using Aero.Scanner.Domain.Aggregates.Companies;
using Aero.Scanner.Domain.Aggregates.Users;
using Aero.Scanner.Domain.Enums;
using Aero.Scanner.Infrastructure;
using Aero.Scanner.Tests.TextMessageParser;
using Aero.Scanner.Tests.Tracking;
using Aero.Shared.Application.Services;
using Aero.Shared.Domain.Identity;
using Aero.Shared.WebUtilities.DependencyInjections;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Aero.Scanner.Tests;

/// <summary>The role and user routes of the Scanner Api, over HTTP (PostgreSQL, Docker).</summary>
[Trait("Kind", "Postgres")]
// Alone: these save through the audit interceptor, see ScannerInboxCollection.
[Collection(nameof(ScannerInboxTests))]
public class IdentityEndpointTests(ScannerPostgresFixture postgres) : IClassFixture<ScannerPostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<(WebApplication App, HttpClient Admin, int AdminId, int PlainId)> StartAsync()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        var app = await TrackingApiHost.StartAsync(cs,
            app =>
            {
                app.MapUserEndpoints();
                app.MapRoleEndpoints();
            },
            services =>
            {
                services.AddUserManagement();
                services.AddScannerIdentity();
                services.AddScoped<IRefreshTokenRevoker, RefreshTokenRevoker>();
            });

        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AeroScanDataContext>();
        db.CompanySet.Add(Company.Create("AYT", "Airport", CompanyType.AirportOperator));
        foreach (var name in new[] { SystemDefinedRoles.Admin, SystemDefinedRoles.RamSupervisor })
            if (!await db.RoleSet.AnyAsync(r => r.Id == name, Ct))
                db.RoleSet.Add(Role.Create(name));
        var admin = await db.UserSet.FirstOrDefaultAsync(u => u.Username == "admin", Ct);
        if (admin is null)
            db.UserSet.Add(admin = User.Create("admin", "hash"));
        var plain = User.Create("plain", "hash");
        db.UserSet.Add(plain);
        await db.SaveChangesAsync(Ct);
        if (!await db.UserRoleSet.AnyAsync(r => r.UserId == admin.Id, Ct))
            db.UserRoleSet.Add(UserRole.Create(admin.Id, SystemDefinedRoles.Admin));
        db.UserProfileSet.AddRange(
            ScannerUserProfile.Create(admin.Id, "AYT", "Admin"), ScannerUserProfile.Create(plain.Id, "AYT", "Plain"));
        await db.SaveChangesAsync(Ct);

        var client = TrackingApiHost.Client(app, SystemDefinedRoles.Admin, "AYT");
        client.DefaultRequestHeaders.Add(TrackingApiHost.CompanyTypeHeader, nameof(CompanyType.AirportOperator));
        return (app, client, admin.Id, plain.Id);
    }

    private static async Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(
        HttpClient client, HttpMethod method, string uri, object? body = null)
    {
        using var request = new HttpRequestMessage(method, uri);
        if (body is not null)
            request.Content = JsonContent.Create(body);
        using var response = await client.SendAsync(request, Ct);
        var text = await response.Content.ReadAsStringAsync(Ct);
        return (response.StatusCode, text.Length == 0 ? default : JsonDocument.Parse(text).RootElement.Clone());
    }

    private static string ErrorCode(JsonElement body) => body.GetProperty("errors")[0].GetProperty("code").GetString()!;

    private static object Update(string displayName, params string[] roles) =>
        new { displayName, roleNames = roles, companyCode = "AYT" };

    [Fact(DisplayName = "A second role or user of the same name is a conflict")]
    public async Task Duplicates_conflict()
    {
        var (app, admin, _, _) = await StartAsync();
        await using var _app = app;

        var role = await SendAsync(admin, HttpMethod.Post, "/api/roles", new { name = SystemDefinedRoles.RamSupervisor });
        Assert.Equal((HttpStatusCode.Conflict, "ROLE_EXISTS"), (role.Status, ErrorCode(role.Body)));
        var user = await SendAsync(admin, HttpMethod.Post, "/api/users",
            new { username = "plain", displayName = "P", password = "secret123", roleNames = Array.Empty<string>(), companyCode = "AYT" });
        Assert.Equal((HttpStatusCode.Conflict, "USERNAME_TAKEN"), (user.Status, ErrorCode(user.Body)));
    }

    [Fact(DisplayName = "The roles of the admin user cannot be changed; its other details can")]
    public async Task Admin_roles_are_fixed()
    {
        var (app, admin, adminId, plainId) = await StartAsync();
        await using var _app = app;

        var removed = await SendAsync(admin, HttpMethod.Put, $"/api/users/{adminId}", Update("Admin"));
        Assert.Equal((HttpStatusCode.Conflict, "USER_PROTECTED"), (removed.Status, ErrorCode(removed.Body)));
        var added = await SendAsync(admin, HttpMethod.Put, $"/api/users/{adminId}",
            Update("Admin", SystemDefinedRoles.Admin, SystemDefinedRoles.RamSupervisor));
        Assert.Equal(HttpStatusCode.Conflict, added.Status);

        var renamed = await SendAsync(admin, HttpMethod.Put, $"/api/users/{adminId}", Update("Boss", SystemDefinedRoles.Admin));
        Assert.Equal(HttpStatusCode.OK, renamed.Status);
        Assert.Equal("Boss", renamed.Body.GetProperty("data").GetProperty("displayName").GetString());
        Assert.Equal(SystemDefinedRoles.Admin, Assert.Single(renamed.Body.GetProperty("data").GetProperty("roles").EnumerateArray()).GetString());

        var other = await SendAsync(admin, HttpMethod.Put, $"/api/users/{plainId}", Update("Plain", SystemDefinedRoles.RamSupervisor));
        Assert.Equal(HttpStatusCode.OK, other.Status);
    }

    [Fact(DisplayName = "Roles are maintained by administrators and read by ramp supervisors")]
    public async Task Roles_are_maintained()
    {
        var (app, admin, _, _) = await StartAsync();
        await using var _app = app;
        using var ramp = TrackingApiHost.Client(app, SystemDefinedRoles.RamSupervisor, "AYT");
        using var agent = TrackingApiHost.Client(app, SystemDefinedRoles.BaggageAgent, "AYT");

        Assert.Equal(HttpStatusCode.OK, (await SendAsync(ramp, HttpMethod.Get, "/api/permissions")).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(agent, HttpMethod.Get, "/api/permissions")).Status);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(ramp, HttpMethod.Get, "/api/roles")).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(agent, HttpMethod.Get, "/api/roles")).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(ramp, HttpMethod.Post, "/api/roles", new { name = "Viewer" })).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(ramp, HttpMethod.Delete, "/api/roles/Admin")).Status);

        Assert.Equal(HttpStatusCode.Created, (await SendAsync(admin, HttpMethod.Post, "/api/roles", new { name = "Viewer" })).Status);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(admin, HttpMethod.Put, "/api/roles/Viewer", new { name = "x", description = "d" })).Status);
        Assert.Equal("d", (await SendAsync(ramp, HttpMethod.Get, "/api/roles/Viewer")).Body.GetProperty("data").GetProperty("description").GetString());
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(ramp, HttpMethod.Get, "/api/roles/Viewer/permissions")).Status);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(admin, HttpMethod.Delete, "/api/roles/Viewer")).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(admin, HttpMethod.Get, "/api/roles/Viewer")).Status);
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(admin, HttpMethod.Delete, "/api/roles/Admin")).Status);
        // The Scanner has no role history route.
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(admin, HttpMethod.Get, "/api/roles/Admin/audit")).Status);
    }
}
