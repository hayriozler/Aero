extern alias web;

using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Aero.Flight.Api.Endpoints.Identities;
using Aero.Flight.Api.Endpoints.Rules;
using Aero.Flight.Application;
using Aero.Flight.Application.Interfaces;
using Aero.Flight.Application.Rules;
using Aero.Flight.Domain.Identity;
using Aero.Flight.Infrastructure.Persistence;
using Aero.Shared.Application.Persistence;
using Aero.Shared.Application.Services;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Contracts.Tenancy;
using Aero.Shared.Contracts.Responses;
using Aero.Shared.Infrastructure.Authorization;
using FluentValidation;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PermissionsClient = web::Aero.Flight.Web.Services.Identity.PermissionsClient;
using RulesClient = web::Aero.Flight.Web.Services.Rules.RulesClient;

namespace Aero.Flight.Tests;

/// <summary>Who may read and who may change rules, over HTTP on the in-memory database, and what the Web client says to a 403.</summary>
public class RuleEndpointTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<(WebApplication App, HttpClient Client)> StartAsync(string role)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        var database = Guid.NewGuid().ToString();
        builder.Services.AddDbContext<AeroFlightDbContext>(o => o.UseInMemoryDatabase(database));
        builder.Services.AddScoped<IDataStoreContext>(sp => sp.GetRequiredService<AeroFlightDbContext>());
        builder.Services.AddScoped<IFlightDbContext>(sp => sp.GetRequiredService<AeroFlightDbContext>());
        builder.Services.AddMemoryCache();
        builder.Services.AddScoped<ITenantContext, TestTenant>();
        builder.Services.AddFlightApplication();
        builder.Services.AddValidatorsFromAssemblyContaining<RuleRequestValidator>();
        builder.Services.AddSingleton<IUserPermissionService, RoleMap>();
        builder.Services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
        builder.Services.AddScoped<IAuthorizationHandler, PermissionAuthorizationHandler>();
        builder.Services.AddAuthorization();
        builder.Services.AddAuthentication("test").AddScheme<AuthenticationSchemeOptions, HeaderAuthentication>("test", _ => { });
        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapRuleEndpoints();
        app.MapMyPermissionEndpoints();
        await app.StartAsync(Ct);

        var client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
        client.DefaultRequestHeaders.Add("X-Test-Role", role);
        return (app, client);
    }

    private static object NewRule(string name) => new
    {
        name,
        description = (string?)null,
        triggers = new[] { "FlightCreated" },
        isEnabled = true,
        stopOnMatch = false,
        conditionGroups = Array.Empty<object>(),
        actions = Array.Empty<object>()
    };

    private static async Task<HttpStatusCode> SendAsync(HttpClient client, HttpMethod method, string uri, object? body = null)
    {
        using var request = new HttpRequestMessage(method, uri);
        if (body is not null)
            request.Content = JsonContent.Create(body);
        using var response = await client.SendAsync(request, Ct);
        return response.StatusCode;
    }

    [Fact]
    public async Task A_user_with_only_rule_view_reads_rules_and_cannot_change_them()
    {
        var (app, viewer) = await StartAsync("Viewer");
        await using var _ = app;
        Assert.Equal(HttpStatusCode.OK, await SendAsync(viewer, HttpMethod.Get, "/api/rules"));
        Assert.Equal(HttpStatusCode.OK, await SendAsync(viewer, HttpMethod.Get, "/api/rules/metadata"));
        Assert.Equal(HttpStatusCode.NotFound, await SendAsync(viewer, HttpMethod.Get, "/api/rules/1"));
        Assert.Equal(HttpStatusCode.Forbidden, await SendAsync(viewer, HttpMethod.Post, "/api/rules", NewRule("x")));
        Assert.Equal(HttpStatusCode.Forbidden, await SendAsync(viewer, HttpMethod.Put, "/api/rules/1", NewRule("x")));
        Assert.Equal(HttpStatusCode.Forbidden, await SendAsync(viewer, HttpMethod.Delete, "/api/rules/1"));
        Assert.Equal(HttpStatusCode.Forbidden, await SendAsync(viewer, HttpMethod.Put, "/api/rules/1/enabled", new { isEnabled = false }));
    }

    [Fact]
    public async Task The_admin_reads_creates_changes_and_deletes_rules()
    {
        var (app, client) = await StartAsync("Admin");
        await using var _ = app;
        Assert.Equal(HttpStatusCode.OK, await SendAsync(client, HttpMethod.Get, "/api/rules"));
        Assert.Equal(HttpStatusCode.OK, await SendAsync(client, HttpMethod.Get, "/api/rules/metadata"));
        var created = await client.PostAsJsonAsync("/api/rules", NewRule("one"), Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await created.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>(Ct)).GetProperty("data").GetProperty("id").GetInt32();
        Assert.Equal(HttpStatusCode.OK, await SendAsync(client, HttpMethod.Get, $"/api/rules/{id}"));
        Assert.Equal(HttpStatusCode.OK, await SendAsync(client, HttpMethod.Put, $"/api/rules/{id}", NewRule("two")));
        Assert.Equal(HttpStatusCode.NoContent, await SendAsync(client, HttpMethod.Put, $"/api/rules/{id}/enabled", new { isEnabled = false }));
        Assert.Equal(HttpStatusCode.NoContent, await SendAsync(client, HttpMethod.Delete, $"/api/rules/{id}"));
    }

    [Fact]
    public async Task The_web_client_words_a_403_plainly()
    {
        var (app, viewer) = await StartAsync("Viewer");
        await using var _ = app;
        var client = new RulesClient(viewer, new HttpContextAccessor());

        var denied = await Assert.ThrowsAsync<ApiException>(() => client.SetEnabledAsync(1, false, Ct));
        Assert.Equal(403, denied.StatusCode);
        Assert.Equal("You do not have permission to do this.", denied.Message);
    }

    [Fact]
    public async Task Each_rule_change_needs_its_own_permission()
    {
        var (app, editor) = await StartAsync("RuleEditor");
        await using var _ = app;
        Assert.Equal(HttpStatusCode.OK, await SendAsync(editor, HttpMethod.Get, "/api/rules"));
        Assert.Equal(HttpStatusCode.Forbidden, await SendAsync(editor, HttpMethod.Post, "/api/rules", NewRule("x")));
        Assert.Equal(HttpStatusCode.Forbidden, await SendAsync(editor, HttpMethod.Delete, "/api/rules/1"));
        Assert.NotEqual(HttpStatusCode.Forbidden, await SendAsync(editor, HttpMethod.Put, "/api/rules/1/enabled", new { isEnabled = false }));
    }

    [Fact]
    public async Task The_web_permissions_client_lists_what_the_user_may_do()
    {
        var (app, viewer) = await StartAsync("Viewer");
        await using var _ = app;
        var mine = await new PermissionsClient(viewer, new HttpContextAccessor()).GetMineAsync(Ct);
        Assert.Contains(FlightPermissions.RuleView, mine);
        Assert.DoesNotContain(Aero.Shared.Domain.Identity.Permissions.RoleView, mine);

        var (adminApp, admin) = await StartAsync("Admin");
        await using var __ = adminApp;
        Assert.Contains(Aero.Shared.Domain.Identity.Permissions.RoleView,
            await new PermissionsClient(admin, new HttpContextAccessor()).GetMineAsync(Ct));
    }

    private sealed class TestTenant : ITenantContext
    {
        public string TenantId => "test";
        public bool IsResolved => true;
        public string? GetSettingValue(string key) => null;
        public Task<string?> GetSettingValueAsync(string key, CancellationToken cancellationToken = default) => Task.FromResult<string?>(null);
        public void Set(TenantInfo tenant) { }
    }

    private sealed class RoleMap : IUserPermissionService
    {
        public Task<IReadOnlySet<string>> GetPermissionsAsync(IReadOnlyCollection<string> roleNames, CancellationToken ct)
        {
            string[] codes = roleNames.Contains("Admin")
                ? [FlightPermissions.RuleView, FlightPermissions.RuleCreate, FlightPermissions.RuleUpdate, FlightPermissions.RuleDelete, Aero.Shared.Domain.Identity.Permissions.RoleView]
                : roleNames.Contains("RuleEditor") ? [FlightPermissions.RuleView, FlightPermissions.RuleUpdate]
                : roleNames.Contains("Viewer") ? [FlightPermissions.RuleView] : [];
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
