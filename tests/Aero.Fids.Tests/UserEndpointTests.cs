using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Aero.Fids.Infrastructure.Persistence;
using Aero.Shared.WebUtilities.EndPoints;
using Aero.Shared.Application.Persistence;
using Aero.Shared.Application.Services;
using Aero.Shared.Domain.Identity;
using Aero.Shared.Infrastructure.Services;
using Aero.Shared.WebUtilities.DependencyInjections;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Aero.Fids.Tests;

/// <summary>The user routes of the FIDS host, over HTTP, on the in-memory database.</summary>
public class UserEndpointTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<(WebApplication App, HttpClient Client, int AdminId, int PlainId)> StartAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        var database = Guid.NewGuid().ToString();
        builder.Services.AddDbContext<FidsDbContext>(o => o.UseInMemoryDatabase(database));
        builder.Services.AddScoped<IDataStoreContext>(sp => sp.GetRequiredService<FidsDbContext>());
        builder.Services.AddUserManagement();
        builder.Services.AddSingleton<IPasswordHasherService, PasswordHasherService>();
        // Replaces the database lookup that AddUserManagement registers.
        builder.Services.AddSingleton<IUserPermissionService, AdminMayDoAll>();
        builder.Services.AddAuthorization();
        builder.Services.AddAuthentication("test").AddScheme<AuthenticationSchemeOptions, HeaderAuthentication>("test", _ => { });
        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapIdentityUserEndpoints();
        await app.StartAsync(Ct);

        int adminId, plainId;
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FidsDbContext>();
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
    public async Task A_second_user_of_the_same_name_is_a_conflict()
    {
        var (app, client, _, _) = await StartAsync();
        await using var _app = app;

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
    public async Task A_users_history_is_under_audit_as_in_the_other_hosts()
    {
        var (app, client, _, plainId) = await StartAsync();
        await using var _app = app;

        // The route exists. FIDS has no user history tables, so it cannot answer (500, as /audits did before).
        Assert.NotEqual(HttpStatusCode.NotFound, (await SendAsync(client, HttpMethod.Get, $"/api/users/{plainId}/audit")).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, HttpMethod.Get, $"/api/users/{plainId}/audits")).Status);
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

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, HttpMethod.Delete, $"/api/users/{id}")).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, HttpMethod.Get, $"/api/users/{id}")).Status);
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(client, HttpMethod.Delete, $"/api/users/{adminId}")).Status);
        // The FIDS host has no role routes.
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, HttpMethod.Get, "/api/roles")).Status);
    }
    private sealed class AdminMayDoAll : IUserPermissionService
    {
        public Task<IReadOnlySet<string>> GetPermissionsAsync(IReadOnlyCollection<string> roleNames, CancellationToken ct)
        {
            string[] codes = roleNames.Contains("Admin") ? [Permissions.UserManage, Permissions.RoleManage] : [];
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
