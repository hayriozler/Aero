using Aero.Flight.Contracts.Identity;
using Aero.Flight.Web.Services;
using Aero.Shared.Contracts.Tenancy;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Antiforgery;
using System.Security.Claims;

namespace Aero.Flight.Web.Endpoints.Auth;

public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        // Accepts: without it this endpoint ties with the /login Razor component for a form POST (AmbiguousMatchException).
        // The antiforgery token is checked inside the handler, not by the middleware: a stale login page (token minted for an
        // anonymous visitor, then signed in from another tab; or a missing antiforgery cookie) would otherwise end in a
        // BadHttpRequestException. The check stays on; a failure signs out any stale cookie and returns to the login page.
        app.MapPost("/login", async (
            HttpContext ctx, IAntiforgery antiforgery, IApiClient api, ILoggerFactory loggers, CancellationToken ct) =>
        {
            if (!ctx.Request.HasFormContentType || !await antiforgery.IsRequestValidAsync(ctx))
            {
                await ctx.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                return Results.Redirect("/login?error=expired");
            }

            var data = await ctx.Request.ReadFormAsync(ct);
            var form = new LoginFormModel(
                data["TenantId"].ToString().Trim(), data["Username"].ToString().Trim(), data["Password"].ToString(),
                data["ReturnUrl"].ToString());

            var retry = LoginRetry.Url("1", form.TenantId, form.Username);
            if (form.TenantId.Length == 0 || form.Username.Length == 0 || form.Password.Length == 0)
                return Results.Redirect(retry);

            var result = await api.LoginAsync(form.TenantId, form.Username, form.Password, ct);
            if (result is null)
            {
                // The user name is logged, the password never.
                loggers.CreateLogger("Aero.Flight.Web.Login").LogWarning("Failed login for user {Username} of tenant {TenantId}", Shorten(form.Username), Shorten(form.TenantId));
                return Results.Redirect(retry);
            }

            var claims = new List<Claim>
            {
                new(ClaimTypes.Name, result.Username),
                new(TenantClaimTypes.Tenant, form.TenantId),
                new("TimeZoneManager", result.TimeZone),
                new("tenantDateFormat", result.DateFormat),
                new("tenantTimeFormat", result.TimeFormat),
                new("api_token", result.Token),
                new("api_token_expires", result.ExpiresAt.ToString("O")),
            };
            claims.AddRange(result.Roles.Select(r => new Claim(ClaimTypes.Role, r)));

            var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
            await ctx.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal);

            var isLocalUrl = form.ReturnUrl is ['/', not '/', ..];
            return Results.Redirect(isLocalUrl ? form.ReturnUrl! : "/");
        }).Accepts<LoginFormModel>("application/x-www-form-urlencoded", "multipart/form-data").AllowAnonymous().DisableAntiforgery();

        app.MapPost("/logout", async (HttpContext ctx) =>
        {
            await ctx.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Results.Redirect("/login");
        }).DisableAntiforgery();

        return app;
    }

    private static string Shorten(string value) => value.Length <= 64 ? value : value[..64];
}


public sealed record LoginFormModel(string TenantId, string Username, string Password, string? ReturnUrl = null);
