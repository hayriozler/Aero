using Aero.Shared.Application.Managers;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Contracts.Responses;
using Aero.Shared.Domain;
using Aero.Shared.Domain.Identity;
using Aero.Shared.Application.Persistence;
using Aero.Shared.Application.Services;
using Microsoft.Extensions.Options;

namespace Aero.Shared.Application.Handlers.Logins;

public sealed class LoginSession(
    IDataStoreContext db,
    IJwtTokenService tokens,
    ITenantContext tenant,
    IAeroConfigManager aeroConfig,
    IOptions<JwtOptions> jwt,
    IEnumerable<ILoginClaimsProvider> claimsProviders)
{
    private const int _refreshTokenDays = 7;

    // The user must be loaded with its roles. Saves any pending changes along with the new refresh token.
    public async Task<LoginResponse> IssueAsync(User user, CancellationToken ct)
    {
        var settings = jwt.Value;

        Dictionary<string, string>? extra = null;
        foreach (var provider in claimsProviders)
        {
            foreach (var (type, value) in await provider.GetClaimsAsync(user, ct))
                (extra ??= [])[type] = value;
        }

        var (token, expiresAt) = tokens.GenerateToken(new JwtOptions
        {
            Key = settings.Key,
            Issuer = settings.Issuer,
            Audience = settings.Audience,
            ExpiryMinutes = settings.ExpiryMinutes,
            TenantId = tenant.TenantId,
            User = user,
            ExtraClaims = extra
        });

        var refreshToken = tokens.GenerateRefreshToken();
        db.RefreshTokenSet.Add(RefreshToken.Create(
            user.Id, tokens.HashRefreshToken(refreshToken), DateTime.UtcNow.AddDays(_refreshTokenDays)));
        await db.SaveChangesAsync(ct);

        var display = await aeroConfig.GetByPrefixAsync("Display.", ct);

        return new LoginResponse(
            token,
            expiresAt,
            user.Id,
            user.Username,
            [.. user.Roles.Select(r => r.RoleName)],
            display.GetValueOrDefault("TimeZone") ?? "UTC",
            display.GetValueOrDefault("DateFormat") ?? "dd/MM/yyyy",
            display.GetValueOrDefault("TimeFormat") ?? "HH:mm",
            refreshToken,
            user.RealName,
            extra);
    }
}
