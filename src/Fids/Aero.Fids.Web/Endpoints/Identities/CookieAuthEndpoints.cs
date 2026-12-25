using Aero.Fids.Domain.Contracts;
using Aero.Shared.Application;
using Aero.Shared.Application.Commands.Logins;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Contracts.Responses;
using Aero.Shared.Contracts.Tenancy;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace Aero.Fids.Web.Endpoints.Identities;

// Handles the native form posts from Pages/Login.razor and the sign-out form in MainLayout.
public static class CookieAuthEndpoints
{
    public static IEndpointRouteBuilder MapCookieAuthEndpoints(this IEndpointRouteBuilder app)
    {
        // Login checks the antiforgery token itself, so an expired form goes back to the login page instead of a 400.
        app.MapPost("/login", Login).AllowAnonymous().DisableAntiforgery();
        app.MapPost("/logout", (Delegate)Logout).AllowAnonymous();
        return app;
    }

    private static async Task<IResult> Login(
        [FromForm] string? tenantId,
        [FromForm] string? username,
        [FromForm] string? password,
        [FromForm] string? returnUrl,
        HttpContext ctx,
        IAntiforgery antiforgery,
        CancellationToken ct)
    {
        var returnQuery = IsLocal(returnUrl) ? "&returnUrl=" + Uri.EscapeDataString(returnUrl!) : string.Empty;
        if (!await antiforgery.IsRequestValidAsync(ctx))
            return Results.Redirect("/login?error=expired" + returnQuery);

        var failure = Results.Redirect(LoginRetry.Url("1", tenantId, username, returnQuery));

        if (string.IsNullOrWhiteSpace(tenantId) || string.IsNullOrWhiteSpace(username) || string.IsNullOrEmpty(password))
            return failure;

        // The tenant must be set before the handler is resolved: its DbContext is built from the tenant's connection string.
        var tenant = await ctx.RequestServices.GetRequiredService<ITenantStore>().FindAsync(tenantId.Trim(), ct);
        if (tenant is null)
        {
            ctx.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(CookieAuthEndpoints))
                .LogWarning("Failed login for user {Username}: unknown tenant {TenantId}", Shorten(username), Shorten(tenantId));
            return failure;
        }
        await ctx.RequestServices.GetRequiredService<FidsTenantResolver>().ResolveAsync(tenant, ct);
        using var tenantScope = ctx.RequestServices.GetRequiredService<ILoggerFactory>()
            .CreateLogger(typeof(CookieAuthEndpoints)).BeginTenantScope(tenant.Id);

        var handler = ctx.RequestServices.GetRequiredService<ICommandHandler<LoginCommand, LoginResponse?>>();
        var result = await handler.HandleAsync(new LoginCommand(username, password), ct);
        if (result is null)
            return failure;

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, result.UserId.ToString()),
            new(ClaimTypes.Name, result.Username),
            new(FidsClaimTypes.Tenant, tenant.Id),
        };
        claims.AddRange(result.Roles.Select(r => new Claim(ClaimTypes.Role, r)));

        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
        await ctx.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal);

        return Results.LocalRedirect(IsLocal(returnUrl) ? returnUrl! : "/");
    }

    private static async Task<IResult> Logout(HttpContext ctx)
    {
        await ctx.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return Results.Redirect("/login");
    }

    private static string Shorten(string value) => value.Length <= 64 ? value : value[..64];

    // Only local paths are followed after sign-in, so the form cannot be used as an open redirect.
    private static bool IsLocal(string? url) =>
        !string.IsNullOrEmpty(url)
        && url[0] == '/'
        && (url.Length == 1 || (url[1] != '/' && url[1] != '\\'));
}
