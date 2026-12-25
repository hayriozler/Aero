using Aero.Scanner.WebApp.Services;
using Aero.Shared.Contracts.Requests;
using Aero.Shared.Contracts.Responses;
using Aero.Shared.Contracts.Tenancy;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Antiforgery;
using System.Security.Claims;

namespace Aero.Scanner.WebApp.EndPoints;

public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var auth = app.MapGroup("/auth");

        // The login form renders an antiforgery token; the handler validates it itself (see below) so a stale session cannot break sign-in.
        auth.MapPost("/signin", async (
            HttpContext ctx,
            IFormCollection form,
            IAntiforgery antiforgery,
            AuthApiClient api) =>
        {
            // The token is checked here instead of by the middleware. A form token is bound to the user it was issued to, and
            // that is the anonymous visitor on /login but can be the previous session's user. The token must still be genuine
            // (signed, and matching the antiforgery cookie); only the user binding is relaxed, because signing in replaces the user.
            var current = ctx.User;
            ctx.User = new ClaimsPrincipal(new ClaimsIdentity());
            var valid = await antiforgery.IsRequestValidAsync(ctx);
            ctx.User = current;
            if (!valid && !await antiforgery.IsRequestValidAsync(ctx))
                return Results.LocalRedirect("/login?error=expired");

            var tenantId = form["tenantId"].ToString().Trim();
            var username = form["username"].ToString().Trim();
            var password = form["password"].ToString();
            var returnUrl = SafeLocalUrl(form["returnUrl"].ToString());

            if (string.IsNullOrWhiteSpace(tenantId) || string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
                return Results.LocalRedirect(LoginRetry.Url("missing", tenantId, username));

            LoginResponse? response;
            try
            {
                response = await api.LoginAsync(tenantId, username, password, ctx.RequestAborted);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return Results.LocalRedirect(LoginRetry.Url("server", tenantId, username));
            }

            if (response is null)
                return Results.LocalRedirect(LoginRetry.Url("invalid", tenantId, username));

            await SessionPrincipalFactory.SignInAsync(ctx, response, tenantId);

            return Results.LocalRedirect(returnUrl);
        }).AllowAnonymous().DisableAntiforgery();

        // The sign-out form lives in the interactive layout, which cannot render an antiforgery token. POST-only plus the
        // SameSite=Strict session cookie keeps a third-party page from signing the user out.
        auth.MapPost("/signout", async (HttpContext ctx, IHttpClientFactory clientFactory) =>
        {
            var refreshToken = ctx.User.FindFirst(SessionPrincipalFactory.RefreshTokenClaim)?.Value;
            var tenantId = ctx.User.FindFirst(SessionPrincipalFactory.TenantClaim)?.Value;
            if (!string.IsNullOrEmpty(refreshToken) && !string.IsNullOrEmpty(tenantId))
            {
                try
                {
                    // Use the dedicated refresh client (no AuthTokenHandler) to reach the logout endpoint
                    var client = clientFactory.CreateClient("refresh");
                    using var request = SessionPrincipalFactory.PostWithTenant("/api/auth/logout", new LogoutRequest(refreshToken), tenantId);
                    await client.SendAsync(request, ctx.RequestAborted);
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
                {
                    // Best effort: the local cookie is removed either way.
                }
            }

            await ctx.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Results.LocalRedirect("/login");
        }).AllowAnonymous().DisableAntiforgery();

        return app;
    }

    /// <summary>Accepts only app-relative paths ("/x"); rejects "//host", "/\\host", absolute URLs and anything with control characters.</summary>
    internal static string SafeLocalUrl(string? url)
    {
        if (string.IsNullOrEmpty(url) || url[0] != '/') return "/";
        if (url.Length > 1 && (url[1] == '/' || url[1] == '\\')) return "/";
        if (url.Any(char.IsControl) || url.Contains('\\')) return "/";
        return url;
    }
}
