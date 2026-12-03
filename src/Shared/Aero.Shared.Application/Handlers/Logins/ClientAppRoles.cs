using System.Diagnostics.CodeAnalysis;
using Aero.Shared.Contracts.Tenancy;

namespace Aero.Shared.Application.Handlers.Logins;

/// <summary>Maps a client application (a row in ClientApp) to the role its client-credentials token carries.</summary>
public static class ClientAppRoles
{
    public const string FidsClientId = ClientAppIds.Fids;

    // The role and its permissions are created by the Flight migrations (IdentitySeeder): flight.view only.
    public const string FidsServiceRole = "FidsService";

    private static readonly Dictionary<string, string> _roles = new(StringComparer.OrdinalIgnoreCase)
    {
        [FidsClientId] = FidsServiceRole
    };

    public static bool TryGetRole(string clientId, [NotNullWhen(true)] out string? role) =>
        _roles.TryGetValue(clientId, out role);
}
