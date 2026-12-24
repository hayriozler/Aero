extern alias web;

using System.Net;
using System.Text.Json;
using Aero.ServiceDefaults;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Contracts.Tenancy;
using Aero.Shared.WebUtilities.EndPoints;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WebApiClient = web::Aero.Flight.Web.Services.ApiClient;

namespace Aero.Flight.Tests;

/// <summary>The login screen asks one anonymous endpoint for the tenants and hides the tenant box when there is exactly one.</summary>
public class LoginTenantTests
{
    private const string _secret = "test-secret-value-0123456789";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class FakeTenantStore(params TenantInfo[] tenants) : ITenantStore
    {
        public Task<TenantInfo?> FindAsync(string tenantId, CancellationToken ct = default)
            => Task.FromResult(tenants.FirstOrDefault(t => t.Id == tenantId));

        public Task<IReadOnlyList<TenantInfo>> GetActiveTenantsAsync(CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<TenantInfo>>([.. tenants.Where(t => t.IsActive)]);

        public void Invalidate() { }
    }

    private static TenantInfo Tenant(string id, string name, bool active = true) => new(
        id, name, "LTBA", active,
        [new TenantInterfaceInfo("FLIGHT", [new TenantInterfaceSettingInfo("FLIGHT.ConnectionString", "Host=secret-db;Password=hunter2", true)])]);

    private static async Task<(WebApplication App, HttpClient Client)> StartAsync(params TenantInfo[] tenants)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Gateway:RequireHeader"] = "true",
            ["Gateway:SharedSecret"] = _secret,
        });
        builder.AddGatewayTrust();
        builder.Services.AddSingleton<ITenantStore>(new FakeTenantStore(tenants));
        builder.Services.AddAuthorization();
        builder.Services.AddAuthentication();

        var app = builder.Build();
        app.UseGatewayTrust();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapLoginTenantEndpoint();
        await app.StartAsync(Ct);

        var client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
        client.DefaultRequestHeaders.TryAddWithoutValidation(GatewayTrustSettings.HeaderName, _secret);
        return (app, client);
    }

    [Fact]
    public async Task Anonymous_callers_get_only_id_and_name_of_active_tenants_sorted_by_name()
    {
        var (app, client) = await StartAsync(Tenant("zma", "Zeta Airport"), Tenant("old", "Closed", active: false), Tenant("abc", "Alpha Airport"));
        await using var _a = app;

        var response = await client.GetAsync("/api/auth/tenants", Ct);
        var json = await response.Content.ReadAsStringAsync(Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var doc = JsonDocument.Parse(json);
        var data = doc.RootElement.GetProperty("data").EnumerateArray().ToList();
        Assert.Equal(["abc", "zma"], data.Select(d => d.GetProperty("id").GetString()));
        Assert.Equal(["Alpha Airport", "Zeta Airport"], data.Select(d => d.GetProperty("name").GetString()));
        Assert.All(data, d => Assert.Equal(["id", "name"], d.EnumerateObject().Select(p => p.Name).Order()));
        Assert.DoesNotContain("hunter2", json);
        Assert.DoesNotContain("LTBA", json);
        Assert.DoesNotContain("old", json);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("wrong")]
    public async Task Calls_that_did_not_come_through_the_gateway_are_refused(string? header)
    {
        var (app, _) = await StartAsync(Tenant("abc", "Alpha Airport"));
        await using var _a = app;
        using var direct = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
        if (header is not null)
            direct.DefaultRequestHeaders.TryAddWithoutValidation(GatewayTrustSettings.HeaderName, header);

        var response = await direct.GetAsync("/api/auth/tenants", Ct);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(string.Empty, await response.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task The_web_client_reads_the_list_from_the_endpoint()
    {
        var (app, client) = await StartAsync(Tenant("abc", "Alpha Airport"));
        await using var _a = app;

        var tenants = await new WebApiClient(client, new HttpContextAccessor()).GetLoginTenantsAsync(Ct);

        Assert.Equal([new LoginTenant("abc", "Alpha Airport")], tenants);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task The_web_client_returns_no_tenants_when_the_api_refuses_so_the_box_stays(HttpStatusCode status)
    {
        using var http = new HttpClient(new StatusHandler(status)) { BaseAddress = new Uri("http://api.test") };

        var tenants = await new WebApiClient(http, new HttpContextAccessor()).GetLoginTenantsAsync(Ct);

        Assert.Empty(tenants);
    }

    [Fact]
    public async Task The_web_client_returns_no_tenants_when_the_api_is_unreachable()
    {
        using var http = new HttpClient(new ThrowingHandler()) { BaseAddress = new Uri("http://api.test") };

        Assert.Empty(await new WebApiClient(http, new HttpContextAccessor()).GetLoginTenantsAsync(Ct));
    }

    private sealed class StatusHandler(HttpStatusCode status) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            => Task.FromResult(new HttpResponseMessage(status));
    }

    private sealed class ThrowingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            => throw new HttpRequestException("down");
    }

    [Fact]
    public void One_tenant_is_picked_for_the_user()
        => Assert.Equal("abc", LoginTenantChoice.Single([new LoginTenant("abc", "Alpha")]));

    [Fact]
    public void Two_tenants_none_or_an_unreadable_list_keep_the_box()
    {
        Assert.Null(LoginTenantChoice.Single([new LoginTenant("a", "A"), new LoginTenant("b", "B")]));
        Assert.Null(LoginTenantChoice.Single([]));
        Assert.Null(LoginTenantChoice.Single(null));
        Assert.Null(LoginTenantChoice.Single([new LoginTenant("", "Nameless")]));
    }
}
