using Aero.Shared.Application.Tenancy;
using Aero.Shared.Application.Commands.Logins;
using Aero.Shared.Application.Managers;
using Aero.Shared.Contracts.Responses;
using Aero.Shared.Application.Services;
using Aero.Shared.Domain;
using Aero.Shared.Domain.Identity;
using Microsoft.Extensions.Options;

namespace Aero.Shared.Application.Handlers.Logins;

/// <summary>
/// Client-credentials login for service callers (for example Aero.Fids calling the Flight API).
/// The token is a normal JWT for a synthetic principal named after the client. Its only role comes from
/// <see cref="ClientAppRoles"/>, so a client that has no mapping gets a token that authorises nothing.
/// </summary>
public sealed class ClientTokenCommandHandler(
    IClientAppManager clientApps,
    IJwtTokenService jwtTokenService,
    ITenantContext tenantContext,
    IAeroConfigManager aeroConfig,
    IOptions<JwtOptions> jwt)
    : ICommandHandler<ClientTokenCommand, ClientTokenResponse?>
{
    public async Task<ClientTokenResponse?> HandleAsync(ClientTokenCommand command, CancellationToken ct)
    {
        var verified = await clientApps.VerifyAsync(tenantContext.TenantId, command.ClientId, command.ClientSecret, ct);
        if (!verified)
            return null;

        // A principal that is not stored in the database: the token needs a user for its subject, name and roles.
        var principal = User.Create(command.ClientId, passwordHash: string.Empty, realName: command.ClientId);
        if (ClientAppRoles.TryGetRole(command.ClientId, out var role))
            principal.AssignRole(role);

        var settings = jwt.Value;
        var (token, expiresAt) = jwtTokenService.GenerateToken(new JwtOptions
        {
            Key = settings.Key,
            Issuer = settings.Issuer,
            Audience = settings.Audience,
            ExpiryMinutes = settings.ExpiryMinutes,
            TenantId = tenantContext.TenantId,
            User = principal,
            ExtraClaims = new Dictionary<string, string> { ["client_id"] = command.ClientId }
        });

        var displaySettings = await aeroConfig.GetByPrefixAsync("Display.", ct);
        var timeZone = displaySettings.GetValueOrDefault("TimeZone") ?? "UTC";

        return new ClientTokenResponse(token, expiresAt, timeZone);
    }
}
