using Aero.Scanner.WebApp.Services;
using Aero.Shared.Contracts.Requests;
using Aero.Shared.Contracts.Responses;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace Aero.Scanner.WebApp.EndPoints;

public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var auth = app.MapGroup("/auth");

        // Binding IFormCollection makes the endpoint require a valid antiforgery token (the login form renders one).
        auth.MapPost("/signin", async (
            HttpContext ctx,
            IFormCollection form,
            AuthApiClient api) =>
        {
            var tenantId = form["tenantId"].ToString().Trim();
            var username = form["username"].ToString().Trim();
            var password = form["password"].ToString();
            var returnUrl = SafeLocalUrl(form["returnUrl"].ToString());

            if (string.IsNullOrWhiteSpace(tenantId) || string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
                return Results.LocalRedirect("/login?error=missing");

            LoginResponse? response;
            try
            {
                response = await api.LoginAsync(tenantId, username, password, ctx.RequestAborted);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return Results.LocalRedirect("/login?error=server");
            }

            if (response is null)
                return Results.LocalRedirect("/login?error=invalid");

            await SessionPrincipalFactory.SignInAsync(ctx, response, tenantId);

            return Results.LocalRedirect(returnUrl);
        }).AllowAnonymous();

        // POST + antiforgery so a third-party page cannot sign the user out with a link or image.
        auth.MapPost("/signout", async (HttpContext ctx, IFormCollection form, IHttpClientFactory clientFactory) =>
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
        }).AllowAnonymous();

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
