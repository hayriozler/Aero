using Aero.Shared.Application;
using Aero.Shared.Application.Commands.Logins;
using Aero.Shared.Application.Managers;
using Aero.Shared.Application.Services;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Contracts.Responses;
using Aero.Shared.Domain;
using Aero.Shared.Domain.Identity;
using Microsoft.Extensions.Options;

namespace Aero.TextMessageParser.Api.Auth;

// Client-credentials token for the services that call this API. The client id and secret are a row in the tenant
// catalog's ClientApps table (created by the tenant migrations); the token carries the tenant and the client id.
internal sealed class ClientTokenHandler(
    IClientAppManager clientApps,
    IJwtTokenService jwtTokenService,
    ITenantContext tenantContext,
    IOptions<JwtOptions> jwt,
    ILogger<ClientTokenHandler> logger)
    : ICommandHandler<ClientTokenCommand, ClientTokenResponse?>
{
    public const string ClientIdClaim = "client_id";

    public async Task<ClientTokenResponse?> HandleAsync(ClientTokenCommand command, CancellationToken ct)
    {
        if (!await clientApps.VerifyAsync(tenantContext.TenantId, command.ClientId, command.ClientSecret, ct))
        {
            logger.LogWarning("Client token refused for {ClientId}: unknown client, wrong secret or expired", command.ClientId);
            return null;
        }

        var settings = jwt.Value;
        var (token, expiresAt) = jwtTokenService.GenerateToken(new JwtOptions
        {
            Key = settings.Key,
            Issuer = settings.Issuer,
            Audience = settings.Audience,
            ExpiryMinutes = settings.ExpiryMinutes,
            TenantId = tenantContext.TenantId,
            // The token needs a user for its subject and name; a client app is not a stored user.
            User = User.Create(command.ClientId, passwordHash: string.Empty, realName: command.ClientId),
            ExtraClaims = new Dictionary<string, string> { [ClientIdClaim] = command.ClientId },
        });

        logger.LogInformation("Client token issued for {ClientId}, valid until {ExpiresAt:u}", command.ClientId, expiresAt);
        return new ClientTokenResponse(token, expiresAt, "UTC");
    }
}

internal static class ClientTokenPath
{
    public const string Prefix = "/api/textparser-auth";
}
