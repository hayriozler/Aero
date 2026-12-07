using Aero.Shared.Contracts.Requests;
using Aero.Shared.Contracts.Responses;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;

namespace Aero.Scanner.WebApp.Services;

public sealed class AuthTokenHandler(
    IHttpContextAccessor httpContextAccessor,
    IHttpClientFactory clientFactory,
    CircuitServicesAccessor circuit) : DelegatingHandler
{
    private static readonly TimeSpan _refreshThreshold = TimeSpan.FromMinutes(2);
    private static readonly JwtSecurityTokenHandler _jwtHandler = new();

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var ctx = httpContextAccessor.HttpContext;

        // In-request cache: if a refresh already happened this request, reuse the result
        var jwt = ctx?.Items["__refreshed_jwt"] as string
               ?? ctx?.User.FindFirst(SessionPrincipalFactory.JwtClaim)?.Value;

        if (!string.IsNullOrEmpty(jwt) && IsNearExpiry(jwt))
        {
            var refreshToken = ctx!.Items["__refreshed_refresh_token"] as string
                            ?? ctx.User.FindFirst(SessionPrincipalFactory.RefreshTokenClaim)?.Value;
            var tenantId = ctx.User.FindFirst(SessionPrincipalFactory.TenantClaim)?.Value;

            if (!string.IsNullOrEmpty(refreshToken) && !string.IsNullOrEmpty(tenantId))
            {
                var refreshed = await TryRefreshAsync(ctx, refreshToken, tenantId, cancellationToken);
                if (refreshed is not null)
                    jwt = refreshed;
            }
        }

        if (!string.IsNullOrEmpty(jwt))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", jwt);

        var response = await base.SendAsync(request, cancellationToken);

        if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized)
            circuit.Services?.GetService<ApiAccessNotifier>()?.Report(response.StatusCode);

        return response;
    }

    private static bool IsNearExpiry(string jwt)
    {
        try
        {
            var token = _jwtHandler.ReadJwtToken(jwt);
            return token.ValidTo <= DateTime.UtcNow.Add(_refreshThreshold);
        }
        catch
        {
            return true;
        }
    }

    private async Task<string?> TryRefreshAsync(
        HttpContext ctx, string refreshToken, string tenantId, CancellationToken ct)
    {
        try
        {
            var client = clientFactory.CreateClient("refresh");
            using var request = SessionPrincipalFactory.PostWithTenant("/api/auth/refresh", new RefreshRequest(refreshToken), tenantId);
            var response = await client.SendAsync(request, ct);

            if (!response.IsSuccessStatusCode) return null;

            var result = (await response.Content.ReadFromJsonAsync<ApiResponse<LoginResponse>>(ct))?.Data;
            if (result is null) return null;

            ctx.Items["__refreshed_jwt"] = result.Token;
            ctx.Items["__refreshed_refresh_token"] = result.RefreshToken;

            await TryUpdateCookieAsync(ctx, result, tenantId);

            return result.Token;
        }
        catch
        {
            return null;
        }
    }

    private static async Task TryUpdateCookieAsync(HttpContext ctx, LoginResponse result, string tenantId)
    {
        try
        {
            await SessionPrincipalFactory.SignInAsync(ctx, result, tenantId);
        }
        catch
        {
            // Cookie update is best-effort; failure is acceptable in Blazor Server circuits
        }
    }
}
