using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Aero.Scanner.Api.Endpoints;
using Aero.Scanner.Api.Extensions;
using Aero.Scanner.Application.Validators;
using Aero.Scanner.Contracts.Consts;
using Aero.Scanner.Contracts.Dtos;
using Aero.Scanner.Contracts.Requests;
using Aero.Scanner.Domain.Enums;
using Aero.Scanner.Infrastructure;
using Aero.Scanner.Tests.TextMessageParser;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Contracts.Tenancy;
using Aero.Shared.Domain;
using Aero.Shared.Infrastructure.Diagnostics;
using FluentValidation;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Aero.Scanner.Tests.Tracking;

/// <summary>The tracking point endpoints with the real policies, validators and database wiring (PostgreSQL, Docker).</summary>
[Trait("Kind", "Postgres")]
public class TrackingPointEndpointTests(ScannerPostgresFixture postgres) : IClassFixture<ScannerPostgresFixture>
{
    private const string _points = "/api/tracking/points";
    private const string _roleHeader = "X-Test-Role";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact(DisplayName = "An administrator maintains points and aliases; a ramp supervisor only reads; a point is deactivated, not removed")]
    public async Task Maintain_points()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await using var app = await StartAsync(cs);
        using var admin = Client(app, SystemDefinedRoles.Admin);
        using var ramp = Client(app, SystemDefinedRoles.RamSupervisor);
        using var anonymous = Client(app, null);
        var create = new CreateTrackingPointRequest(null, " t1 ", "t1-mu-12", "Make-up 12", "makeup", "None", "Departure");

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(_points, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ramp.PostAsJsonAsync(_points, create, Ct)).StatusCode);
        // A number is not the name of a value.
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(_points, create with { PointType = "3" }, Ct)).StatusCode);

        var created = await admin.PostAsJsonAsync(_points, create, Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var point = (await created.Content.ReadFromJsonAsync<TrackingPointDto>(Ct))!;
        // Without an airport code the point is at the tenant's home airport.
        Assert.Equal(("AYT", "T1", "T1-MU-12", "MakeUp", true), (point.AirportCode, point.TerminalCode, point.Code, point.PointType, point.IsActive));
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(_points, create, Ct)).StatusCode);

        var update = new UpdateTrackingPointRequest("AYT", null, "T1-MU-12", "Make-up twelve", "MakeUp", "Load", "Departure", true, true, true);
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"{_points}/{point.Id}", update, Ct)).StatusCode);
        var read = (await ramp.GetFromJsonAsync<TrackingPointDto>($"{_points}/{point.Id}", Ct))!;
        Assert.Equal(("Load", null, true, true), (read.Stage753, read.TerminalCode, read.RequiresContainer, read.CountsAsAircraftLoad));

        var aliases = $"{_points}/{point.Id}/aliases";
        var added = await admin.PostAsJsonAsync(aliases, new CreateTrackingPointAliasRequest("bhs-mu12"), Ct);
        Assert.Equal(HttpStatusCode.Created, added.StatusCode);
        var alias = (await added.Content.ReadFromJsonAsync<TrackingPointAliasDto>(Ct))!;
        Assert.Equal("BHS-MU12", alias.Code);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(aliases, new CreateTrackingPointAliasRequest("BHS-MU12"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsJsonAsync($"{_points}/999/aliases", new CreateTrackingPointAliasRequest("X"), Ct)).StatusCode);
        Assert.Equal([alias], await ramp.GetFromJsonAsync<List<TrackingPointAliasDto>>(aliases, Ct));
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"{aliases}/{alias.Id}", Ct)).StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden, (await ramp.DeleteAsync($"{_points}/{point.Id}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"{_points}/{point.Id}", Ct)).StatusCode);
        Assert.Empty((await ramp.GetFromJsonAsync<List<TrackingPointDto>>(_points, Ct))!);
        Assert.False(Assert.Single((await ramp.GetFromJsonAsync<List<TrackingPointDto>>(_points + "?includeInactive=true", Ct))!).IsActive);

        await using var db = ScannerPostgresFixture.CreateContext(cs);
        Assert.Equal(3, await db.TrackingPointLogSet.CountAsync(Ct));      // added, changed, deactivated
        Assert.Equal(2, await db.TrackingPointAliasLogSet.CountAsync(Ct)); // added, removed
    }

    private static async Task<WebApplication> StartAsync(string cs)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Jwt:Key"] = new string('k', 64) });
        var tenant = new FixedTenant(cs);
        builder.Services.AddSingleton<ITenantContext>(tenant);
        builder.Services.AddSingleton<ITenantStore>(tenant);
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddScoped<QueryCollector>();
        builder.Services.AddScannerInfrastructure();
        builder.Services.AddValidatorsFromAssemblyContaining<LoginRequestValidator>();
        builder.Services.AddAeroScanJwtAuth(builder.Configuration);
        // The caller is named by a header instead of a token; the policies are the real ones.
        builder.Services.AddAuthentication("test").AddScheme<AuthenticationSchemeOptions, HeaderAuthentication>("test", _ => { });

        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapTrackingPointEndpoints();
        await app.StartAsync(Ct);
        return app;
    }

    private static HttpClient Client(WebApplication app, string? role)
    {
        var client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
        if (role is not null)
            client.DefaultRequestHeaders.Add(_roleHeader, role);
        return client;
    }

    private sealed class HeaderAuthentication(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var role = Request.Headers[_roleHeader].ToString();
            if (role.Length == 0)
                return Task.FromResult(AuthenticateResult.NoResult());
            var identity = new ClaimsIdentity(
                [new Claim(ClaimTypes.Role, role), new Claim(ScannerClaimTypes.CompanyType, nameof(CompanyType.HandlingAgent))], Scheme.Name);
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)));
        }
    }

    private sealed class FixedTenant(string connectionString) : ITenantContext, ITenantStore
    {
        private readonly TenantInfo _tenant = new("AYT", "AYT", "AYT", true, []);

        public string TenantId => _tenant.Id;
        public bool IsResolved => true;
        public string? GetSettingValue(string key) => key == TenantInterfaceSettingConst.ScannerConnectionStringKey ? connectionString : null;
        public Task<string?> GetSettingValueAsync(string key, CancellationToken cancellationToken = default) => Task.FromResult(GetSettingValue(key));
        public void Set(TenantInfo tenant) => throw new NotSupportedException();
        public Task<TenantInfo?> FindAsync(string tenantId, CancellationToken ct = default) => Task.FromResult<TenantInfo?>(_tenant);
        public Task<IReadOnlyList<TenantInfo>> GetActiveTenantsAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<TenantInfo>>([_tenant]);
        public void Invalidate() { }
    }
}
