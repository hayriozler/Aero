using Aero.Fids.Domain;

namespace Aero.Fids.Application.Clients;

public interface IConnectedClientsRegistry
{
    void Register(string connectionId, ConnectedClientInfo info);
    ConnectedClientInfo? Unregister(string connectionId);
    IReadOnlyList<ConnectedClientInfo> GetConnected(string tenantId);

    /// <summary>The tenants with a connected screen that follows the airport's language.</summary>
    IReadOnlyList<string> GetTenantsFollowingLanguage();

    /// <summary>The connections showing one bank, each with the screen position it connected as.</summary>
    IReadOnlyList<(string ConnectionId, int Position)> GetBankScreens(string tenantId, string bankName);
}
