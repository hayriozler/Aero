extern alias web;

using System.Security.Claims;
using System.Text.Encodings.Web;
using Aero.Flight.Api.Endpoints.Identities;
using Aero.Flight.Application;
using Aero.Flight.Infrastructure.Persistence;
using Aero.Shared.Application.Persistence;
using Aero.Shared.Application.Services;
using Aero.Shared.Application.Validators.Logins;
using Aero.Shared.Domain.Identity;
using Aero.Shared.Infrastructure.Interceptors;
using Aero.Shared.Infrastructure.Services;
using Aero.Shared.WebUtilities.EndPoints;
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
using Testcontainers.PostgreSql;
using ApiClient = web::Aero.Flight.Web.Services.ApiClient;

namespace Aero.Flight.Tests;

/// <summary>The role calls of the Flight.Web client, except history, run against the real role and user endpoints (Docker).</summary>
[Trait("Kind", "Postgres")]
public class RoleClientTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("Dispatcher")]
    [InlineData("Night shift #2")]
    public async Task Role_calls_reach_the_role_they_name(string name)
    {
        await using var container = new PostgreSqlBuilder("postgres:18.6").Build();
        await container.StartAsync(Ct);
        await using var app = Build(container.GetConnectionString());
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AeroFlightDbContext>();
        await db.Database.EnsureCreatedAsync(Ct);
        var (code, description) = Permissions.All.First();
        db.PermissionSet.Add(Permission.Create(code, description));
        await db.SaveChangesAsync(Ct);
        await app.StartAsync(Ct);
        using var http = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
        var client = new ApiClient(http, new HttpContextAccessor());

        await client.CreateRoleAsync(name, "a role", Ct);
        var user = await client.CreateUserAsync("jane", "Passw0rd!123", null, Ct);

        await client.SetRolePermissionsAsync(name, [code], Ct);
        Assert.Equal([code], await client.GetRolePermissionsAsync(name, Ct));

        await client.AssignUserRoleAsync(user.Id, name, Ct);
        Assert.Equal([name], Assert.Single(await client.GetUsersAsync(Ct)).Roles);

        await client.RemoveUserRoleAsync(user.Id, name, Ct);
        Assert.Empty(Assert.Single(await client.GetUsersAsync(Ct)).Roles);

        Assert.True(await client.DeleteRoleAsync(name, Ct));
        Assert.Empty(await client.GetRolesAsync(Ct));
        Assert.False(await client.DeleteRoleAsync(name, Ct));
    }

    private static WebApplication Build(string connectionString)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        var services = builder.Services;
        services.AddHttpContextAccessor();
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<AuditInterceptor>();
        services.AddScoped<IPasswordHasherService, PasswordHasherService>();
        services.AddDbContext<AeroFlightDbContext>((sp, options) =>
            options.UseNpgsql(connectionString).AddInterceptors(sp.GetRequiredService<AuditInterceptor>()));
        services.AddScoped<IDataStoreContext>(sp => sp.GetRequiredService<AeroFlightDbContext>());
        services.AddFlightApplication();
        services.AddValidatorsFromAssemblyContaining<LoginCommandValidator>();

        // Authorization is not what is tested here: every caller is signed in and passes every policy.
        services.AddAuthentication("test").AddScheme<AuthenticationSchemeOptions, SignedIn>("test", null);
        services.AddAuthorization();
        services.AddSingleton<IAuthorizationPolicyProvider, AllowSignedIn>();

        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapIdentityUserEndpoints();
        app.MapRoleEndpoints();
        return app;
    }

    private sealed class SignedIn(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "tester")], Scheme.Name));
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name)));
        }
    }

    private sealed class AllowSignedIn(IOptions<AuthorizationOptions> options) : DefaultAuthorizationPolicyProvider(options)
    {
        public override Task<AuthorizationPolicy?> GetPolicyAsync(string policyName) =>
            Task.FromResult<AuthorizationPolicy?>(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
    }
}
