using System.Security.Claims;
using System.Text.Encodings.Web;
using Aero.Scanner.Api.Extensions;
using Aero.Scanner.Api.Tenancy;
using Aero.Scanner.Application;
using Aero.Scanner.Application.Validators;
using Aero.Scanner.Contracts.Consts;
using Aero.Scanner.Domain.Enums;
using Aero.Scanner.Infrastructure;
using Aero.Shared.Application.Services;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Contracts.Tenancy;
using Aero.Shared.Domain;
using Aero.Shared.Infrastructure.Diagnostics;
using Aero.Shared.Infrastructure.Services;
using FluentValidation;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Aero.Scanner.Tests.Tracking;

/// <summary>Scanner endpoints with the real policies, validators and database wiring. Headers stand in for the token.</summary>
internal static class TrackingApiHost
{
    private const string _roleHeader = "X-Test-Role";
    private const string _companyHeader = "X-Test-Company";
    private const string _deviceHeader = "X-Test-Device";
    private const string _tenantHeader = "X-Test-Tenant";
    /// <summary>Set on a client to make its company an airport operator; without it the caller is a handling agent.</summary>
    public const string CompanyTypeHeader = "X-Test-Company-Type";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static Task<WebApplication> StartAsync(string cs, Action<WebApplication> map, Action<IServiceCollection>? services = null) =>
        StartAsync(cs, map, realTokens: false, services);

    /// <summary>
    /// As <see cref="StartAsync(string, Action{WebApplication}, Action{IServiceCollection})"/>, but the caller sends a token the host issues and checks as
    /// the Scanner Api does.
    /// </summary>
    public static Task<WebApplication> StartWithTokensAsync(string cs, Action<WebApplication> map) => StartAsync(cs, map, realTokens: true);

    private static async Task<WebApplication> StartAsync(
        string cs, Action<WebApplication> map, bool realTokens, Action<IServiceCollection>? services = null)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Key"] = new string('k', 64),
            ["Jwt:Issuer"] = "test",
            ["Jwt:Audience"] = "test",
        });
        var tenant = new FixedTenant(cs);
        builder.Services.AddSingleton<ITenantContext>(tenant);
        builder.Services.AddSingleton<ITenantStore>(tenant);
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddScoped<QueryCollector>();
        builder.Services.AddScannerInfrastructure();
        builder.Services.AddScannerApplication();
        builder.Services.AddValidatorsFromAssemblyContaining<LoginRequestValidator>();
        builder.Services.AddSingleton<IPasswordHasherService, PasswordHasherService>();
        builder.Services.AddAeroScanJwtAuth(builder.Configuration);
        if (realTokens)
        {
            builder.Services.Configure<JwtOptions>(builder.Configuration.GetSection("Jwt"));
            builder.Services.AddSingleton<IJwtTokenService, JwtTokenService>();
        }
        else
        {
            // The caller is named by a header instead of a token; the policies are the real ones.
            builder.Services.AddAuthentication("test").AddScheme<AuthenticationSchemeOptions, HeaderAuthentication>("test", _ => { });
        }

        services?.Invoke(builder.Services);
        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        map(app);
        await app.StartAsync(Ct);
        return app;
    }

    /// <summary>
    /// As <see cref="StartAsync(string, Action{WebApplication}, Action{IServiceCollection})"/>, with several tenants, each with its own database: the caller's "tenant" claim chooses one
    /// through the real tenant middleware.
    /// </summary>
    public static async Task<WebApplication> StartTenantsAsync(IReadOnlyDictionary<string, string> databases, Action<WebApplication> map)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Jwt:Key"] = new string('k', 64) });
        builder.Services.AddSingleton<ITenantStore>(new Catalog(databases));
        builder.Services.AddScoped<ITenantContext, TenantContext>();
        builder.Services.AddScoped<ScannerTenantResolver>();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddScoped<QueryCollector>();
        builder.Services.AddScannerInfrastructure();
        builder.Services.AddScannerApplication();
        builder.Services.AddValidatorsFromAssemblyContaining<LoginRequestValidator>();
        builder.Services.AddSingleton<IPasswordHasherService, PasswordHasherService>();
        builder.Services.AddAeroScanJwtAuth(builder.Configuration);
        builder.Services.AddAuthentication("test").AddScheme<AuthenticationSchemeOptions, HeaderAuthentication>("test", _ => { });

        var app = builder.Build();
        app.UseAuthentication();
        app.UseMiddleware<ScannerTenantMiddleware>();
        app.UseAuthorization();
        map(app);
        await app.StartAsync(Ct);
        return app;
    }

    public static HttpClient Client(WebApplication app, string? role, string? company = null, string? device = null, string? tenant = null)
    {
        var client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
        if (role is not null)
            client.DefaultRequestHeaders.Add(_roleHeader, role);
        if (company is not null)
            client.DefaultRequestHeaders.Add(_companyHeader, company);
        if (device is not null)
            client.DefaultRequestHeaders.Add(_deviceHeader, device);
        if (tenant is not null)
            client.DefaultRequestHeaders.Add(_tenantHeader, tenant);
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
            List<Claim> claims =
                [
                new(ClaimTypes.Role, role),
                new(ScannerClaimTypes.CompanyType,
                    Request.Headers[CompanyTypeHeader].ToString() is { Length: > 0 } type ? type : nameof(CompanyType.HandlingAgent)),
                new("unique_name", "agent"),
            ];
            if (Request.Headers[_companyHeader].ToString() is { Length: > 0 } company)
                claims.Add(new(ScannerClaimTypes.CompanyCode, company));
            if (Request.Headers[_deviceHeader].ToString() is { Length: > 0 } device)
                claims.Add(new("device_id", device));
            if (Request.Headers[_tenantHeader].ToString() is { Length: > 0 } tenant)
                claims.Add(new("tenant", tenant));
            var identity = new ClaimsIdentity(claims, Scheme.Name);
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)));
        }
    }

    private sealed class Catalog(IReadOnlyDictionary<string, string> databases) : ITenantStore
    {
        private readonly Dictionary<string, TenantInfo> _tenants = databases.ToDictionary(d => d.Key, d => new TenantInfo(d.Key, d.Key, d.Key, true,
            [new TenantInterfaceInfo(TenantInterfaceSettingConst.ScannerInterfaceCodeKey,
                [new TenantInterfaceSettingInfo(TenantInterfaceSettingConst.ScannerConnectionStringKey, d.Value)])]));

        public Task<TenantInfo?> FindAsync(string tenantId, CancellationToken ct = default) => Task.FromResult(_tenants.GetValueOrDefault(tenantId));
        public Task<IReadOnlyList<TenantInfo>> GetActiveTenantsAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<TenantInfo>>([.. _tenants.Values]);
        public void Invalidate() { }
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
