using Aero.Fids.Domain;
using System.Collections.Concurrent;

namespace Aero.Fids.Application.Clients;

public sealed class ConnectedClientsRegistry : IConnectedClientsRegistry
{
    private readonly ConcurrentDictionary<string, ConnectedClientInfo> _byConnectionId = new();

    public void Register(string connectionId, ConnectedClientInfo info) => _byConnectionId[connectionId] = info;

    public ConnectedClientInfo? Unregister(string connectionId) => _byConnectionId.TryRemove(connectionId, out var info) ? info : null;

    public IReadOnlyList<ConnectedClientInfo> GetConnected(string tenantId) =>
        [.. _byConnectionId.Values.Where(c => string.Equals(c.TenantId, tenantId, StringComparison.OrdinalIgnoreCase))];

    public IReadOnlyList<(string ConnectionId, ConnectedClientInfo Info)> GetConnections(string tenantId) =>
        [.. _byConnectionId
            .Where(e => string.Equals(e.Value.TenantId, tenantId, StringComparison.OrdinalIgnoreCase))
            .Select(e => (e.Key, e.Value))];

    public IReadOnlyList<string> GetConnectedTenants() =>
        [.. _byConnectionId.Values.Select(c => c.TenantId).Distinct(StringComparer.OrdinalIgnoreCase)];

    public IReadOnlyList<(string ConnectionId, int Position)> GetBankScreens(string tenantId, string bankName) =>
        [.. _byConnectionId
            .Where(e => e.Value.BankPosition is not null &&
                string.Equals(e.Value.TenantId, tenantId, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(e.Value.BankName, bankName, StringComparison.OrdinalIgnoreCase))
            .Select(e => (e.Key, e.Value.BankPosition!.Value))];
}
