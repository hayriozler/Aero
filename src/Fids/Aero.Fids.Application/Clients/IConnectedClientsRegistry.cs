using Aero.Fids.Domain;

namespace Aero.Fids.Application.Clients;

public interface IConnectedClientsRegistry
{
    void Register(string connectionId, ConnectedClientInfo info);
    ConnectedClientInfo? Unregister(string connectionId);
    IReadOnlyList<ConnectedClientInfo> GetConnected(string tenantId);

    /// <summary>The tenant's connected screens with their connection ids.</summary>
    IReadOnlyList<(string ConnectionId, ConnectedClientInfo Info)> GetConnections(string tenantId);

    /// <summary>The tenants with a connected screen.</summary>
    IReadOnlyList<string> GetConnectedTenants();

    /// <summary>The connections showing one bank, each with the screen position it connected as.</summary>
    IReadOnlyList<(string ConnectionId, int Position)> GetBankScreens(string tenantId, string bankName);
}
