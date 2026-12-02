using Aero.Scanner.Contracts.Consts;
using Aero.Shared.Contracts.Responses;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using System.Security.Claims;

namespace Aero.Scanner.WebApp.Services;

/// <summary>Builds the cookie principal from a Shared <see cref="LoginResponse"/> (company data comes from its claims dictionary).</summary>
internal static class SessionPrincipalFactory
{
    internal const string JwtClaim = "jwt";
    internal const string RefreshTokenClaim = "refresh_token";

    internal static ClaimsPrincipal Create(LoginResponse response)
    {
        string Claim(string key) =>
            response.Claims is not null && response.Claims.TryGetValue(key, out var v) ? v : string.Empty;

        var displayName = Claim(ScannerClaimTypes.DisplayName);
        if (displayName.Length == 0) displayName = response.RealName ?? response.Username;

        var claims = new List<Claim>
        {
            new(ClaimTypes.Name, response.Username),
            new(ScannerClaimTypes.DisplayName, displayName),
            new(JwtClaim, response.Token),
            new(RefreshTokenClaim, response.RefreshToken),
        };

        // A user without a Scanner profile has no company claims at all; do not add empty ones.
        foreach (var key in new[] { ScannerClaimTypes.CompanyCode, ScannerClaimTypes.CompanyName, ScannerClaimTypes.CompanyType })
        {
            var value = Claim(key);
            if (value.Length > 0) claims.Add(new Claim(key, value));
        }

        foreach (var role in response.Roles)
            claims.Add(new Claim(ClaimTypes.Role, role));

        return new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
    }

    internal static Task SignInAsync(HttpContext ctx, LoginResponse response) =>
        ctx.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            Create(response),
            new AuthenticationProperties
            {
                IsPersistent = true,
                ExpiresUtc = DateTimeOffset.UtcNow.AddDays(7),
            });
}
