using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Aero.Flight.Api.Endpoints.Identities;
using Aero.Flight.Application;
using Aero.Flight.Infrastructure.Persistence;
using Aero.Shared.Application.Persistence;
using Aero.Shared.Application.Services;
using Aero.Shared.Application.Validators.Logins;
using Aero.Shared.Domain.Identity;
using Aero.Shared.Infrastructure.Authorization;
using Aero.Shared.Infrastructure.Services;
using Aero.Shared.WebUtilities.EndPoints;
using FluentValidation;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Aero.Flight.Tests;

/// <summary>The role and user routes of the Flight Api, over HTTP, on the in-memory database.</summary>
public class IdentityEndpointTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<(WebApplication App, HttpClient Client, int AdminId, int PlainId)> StartAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        var database = Guid.NewGuid().ToString();
        builder.Services.AddDbContext<AeroFlightDbContext>(o => o.UseInMemoryDatabase(database));
        builder.Services.AddScoped<IDataStoreContext>(sp => sp.GetRequiredService<AeroFlightDbContext>());
        builder.Services.AddFlightApplication();
        builder.Services.AddValidatorsFromAssemblyContaining<LoginCommandValidator>();
        builder.Services.AddSingleton<IPasswordHasherService, PasswordHasherService>();
        builder.Services.AddSingleton<IUserPermissionService, AdminMayDoAll>();
        builder.Services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
        builder.Services.AddScoped<IAuthorizationHandler, PermissionAuthorizationHandler>();
        builder.Services.AddAuthorization();
        builder.Services.AddAuthentication("test").AddScheme<AuthenticationSchemeOptions, HeaderAuthentication>("test", _ => { });
        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapIdentityUserEndpoints();
        app.MapRoleEndpoints();
        await app.StartAsync(Ct);

        int adminId, plainId;
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AeroFlightDbContext>();
            db.RoleSet.AddRange(Role.Create("Admin"), Role.Create("Operator"));
            var (admin, plain) = (User.Create("admin", "hash"), User.Create("plain", "hash"));
            db.UserSet.AddRange(admin, plain);
            await db.SaveChangesAsync(Ct);
            db.UserRoleSet.Add(UserRole.Create(admin.Id, "Admin"));
            await db.SaveChangesAsync(Ct);
            (adminId, plainId) = (admin.Id, plain.Id);
        }

        var client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
        client.DefaultRequestHeaders.Add("X-Test-Role", "Admin");
        return (app, client, adminId, plainId);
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

    [Fact]
    public async Task A_second_role_or_user_of_the_same_name_is_a_conflict()
    {
        var (app, client, _, _) = await StartAsync();
        await using var _app = app;

        var role = await SendAsync(client, HttpMethod.Post, "/api/roles", new { name = "Operator" });
        Assert.Equal((HttpStatusCode.Conflict, "ROLE_EXISTS"), (role.Status, ErrorCode(role.Body)));
        var user = await SendAsync(client, HttpMethod.Post, "/api/users", new { username = "plain", password = "secret123" });
        Assert.Equal((HttpStatusCode.Conflict, "USERNAME_TAKEN"), (user.Status, ErrorCode(user.Body)));
    }

    [Fact]
    public async Task The_roles_of_the_admin_user_cannot_be_changed()
    {
        var (app, client, adminId, _) = await StartAsync();
        await using var _app = app;

        var assign = await SendAsync(client, HttpMethod.Post, $"/api/users/{adminId}/roles", new { roleName = "Operator" });
        Assert.Equal((HttpStatusCode.Conflict, "USER_PROTECTED"), (assign.Status, ErrorCode(assign.Body)));
        var remove = await SendAsync(client, HttpMethod.Delete, $"/api/users/{adminId}/roles/Admin");
        Assert.Equal((HttpStatusCode.Conflict, "USER_PROTECTED"), (remove.Status, ErrorCode(remove.Body)));
    }

    [Fact]
    public async Task Users_are_created_read_given_roles_and_deleted()
    {
        var (app, client, adminId, plainId) = await StartAsync();
        await using var _app = app;

        var created = await SendAsync(client, HttpMethod.Post, "/api/users", new { username = "new", password = "secret123", realName = "New" });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        var id = created.Body.GetProperty("data").GetProperty("id").GetInt32();
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await SendAsync(client, HttpMethod.Post, "/api/users", new { username = "x", password = "1" })).Status);

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, HttpMethod.Post, $"/api/users/{id}/roles", new { roleName = "Operator" })).Status);
        var read = await SendAsync(client, HttpMethod.Get, $"/api/users/{id}");
        Assert.Equal("Operator", read.Body.GetProperty("data").GetProperty("roles")[0].GetString());
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, HttpMethod.Delete, $"/api/users/{id}/roles/Operator")).Status);

        var updated = await SendAsync(client, HttpMethod.Put, $"/api/users/{plainId}", new { realName = "Plain" });
        Assert.Equal("Plain", updated.Body.GetProperty("data").GetProperty("realName").GetString());
        Assert.Equal(3, (await SendAsync(client, HttpMethod.Get, "/api/users")).Body.GetProperty("data").GetArrayLength());
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Get, $"/api/users/{id}/audit")).Status);

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, HttpMethod.Delete, $"/api/users/{id}")).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, HttpMethod.Get, $"/api/users/{id}")).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, HttpMethod.Delete, $"/api/users/{id}")).Status);
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(client, HttpMethod.Delete, $"/api/users/{adminId}")).Status);
    }

    [Fact]
    public async Task Roles_and_their_permissions_are_maintained()
    {
        var (app, client, _, _) = await StartAsync();
        await using var _app = app;

        var permissions = await SendAsync(client, HttpMethod.Get, "/api/permissions");
        Assert.Contains(permissions.Body.GetProperty("data").EnumerateArray(), p => p.GetProperty("code").GetString()!.StartsWith("flight."));
        Assert.Equal(HttpStatusCode.Created, (await SendAsync(client, HttpMethod.Post, "/api/roles", new { name = "Viewer" })).Status);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Put, "/api/roles/Viewer", new { name = "ignored", description = "d" })).Status);
        var read = await SendAsync(client, HttpMethod.Get, "/api/roles/Viewer");
        Assert.Equal("d", read.Body.GetProperty("data").GetProperty("description").GetString());
        Assert.Equal(3, (await SendAsync(client, HttpMethod.Get, "/api/roles")).Body.GetProperty("data").GetArrayLength());
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Get, "/api/roles/Viewer/permissions")).Status);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await SendAsync(client, HttpMethod.Put, "/api/roles/Viewer/permissions", new { permissionCodes = new[] { "no.such" } })).Status);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, HttpMethod.Delete, "/api/roles/Viewer")).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, HttpMethod.Get, "/api/roles/Viewer")).Status);
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(client, HttpMethod.Delete, "/api/roles/Admin")).Status);

        client.DefaultRequestHeaders.Remove("X-Test-Role");
        client.DefaultRequestHeaders.Add("X-Test-Role", "Operator");
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(client, HttpMethod.Get, "/api/roles")).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(client, HttpMethod.Get, "/api/users")).Status);
    }

    [Fact]
    public async Task Role_view_reads_and_each_change_needs_its_own_permission()
    {
        var (app, client, _, _) = await StartAsync();
        await using var _app = app;

        client.DefaultRequestHeaders.Remove("X-Test-Role");
        client.DefaultRequestHeaders.Add("X-Test-Role", "RoleViewer");
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Get, "/api/roles")).Status);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Get, "/api/permissions")).Status);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Get, "/api/roles/Operator/permissions")).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(client, HttpMethod.Post, "/api/roles", new { name = "New" })).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(client, HttpMethod.Put, "/api/roles/Operator", new { name = "x" })).Status);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await SendAsync(client, HttpMethod.Put, "/api/roles/Operator/permissions", new { permissionCodes = Array.Empty<string>() })).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(client, HttpMethod.Delete, "/api/roles/Operator")).Status);

        client.DefaultRequestHeaders.Remove("X-Test-Role");
        client.DefaultRequestHeaders.Add("X-Test-Role", "RoleCreateOnly");
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(client, HttpMethod.Get, "/api/roles")).Status);
    }

    [Fact]
    public async Task The_audit_of_a_role_is_read_by_its_name_with_the_view_permission_only()
    {
        var (app, client, adminId, _) = await StartAsync();
        await using var _app = app;

        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Get, "/api/roles/Operator/audit")).Status);

        client.DefaultRequestHeaders.Remove("X-Test-Role");
        client.DefaultRequestHeaders.Add("X-Test-Role", "RoleViewer");
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Get, "/api/roles/FidsService/audit")).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(client, HttpMethod.Get, $"/api/users/{adminId}/audit")).Status);
    }

    [Fact]
    public async Task A_204_response_has_no_body_so_a_proxy_can_pass_it_on()
    {
        var (app, client, _, _) = await StartAsync();
        await using var _app = app;

        Assert.Equal(HttpStatusCode.Created, (await SendAsync(client, HttpMethod.Post, "/api/roles", new { name = "Temp" })).Status);
        using var response = await client.DeleteAsync("/api/roles/Temp", Ct);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync(Ct));
        Assert.Null(response.Content.Headers.ContentType);
    }

    [Fact]
    public async Task User_view_reads_users_and_each_change_needs_its_own_permission()
    {
        var (app, client, adminId, _) = await StartAsync();
        await using var _app = app;

        client.DefaultRequestHeaders.Remove("X-Test-Role");
        client.DefaultRequestHeaders.Add("X-Test-Role", "UserViewer");
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Get, "/api/users")).Status);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Get, $"/api/users/{adminId}")).Status);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Get, $"/api/users/{adminId}/audit")).Status);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await SendAsync(client, HttpMethod.Post, "/api/users", new { username = "new", password = "secret123" })).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(client, HttpMethod.Put, $"/api/users/{adminId}", new { realName = "x" })).Status);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await SendAsync(client, HttpMethod.Post, $"/api/users/{adminId}/roles", new { roleName = "Operator" })).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(client, HttpMethod.Delete, $"/api/users/{adminId}")).Status);
    }

    private sealed class AdminMayDoAll : IUserPermissionService
    {
        public Task<IReadOnlySet<string>> GetPermissionsAsync(IReadOnlyCollection<string> roleNames, CancellationToken ct)
        {
            string[] codes = roleNames.Contains("Admin") ? [.. Permissions.All.Select(p => p.Code)]
                : roleNames.Contains("RoleViewer") ? [Permissions.RoleView]
                : roleNames.Contains("UserViewer") ? [Permissions.UserView]
                : roleNames.Contains("RoleCreateOnly") ? [Permissions.RoleCreate] : [];
            return Task.FromResult<IReadOnlySet<string>>(codes.ToHashSet());
        }
    }

    private sealed class HeaderAuthentication(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var identity = new ClaimsIdentity([new(ClaimTypes.Role, Request.Headers["X-Test-Role"].ToString())], Scheme.Name);
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)));
        }
    }
}
