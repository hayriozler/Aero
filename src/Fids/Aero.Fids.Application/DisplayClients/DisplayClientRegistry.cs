using Aero.Fids.Domain.Boards;
using Aero.Fids.Application.Persistence;
using Aero.Shared.Application.Managers;
using Microsoft.EntityFrameworkCore;
using System.Collections.Concurrent;
using Aero.Shared.Contracts.Tenancy;

namespace Aero.Fids.Application.DisplayClients;

public sealed class DisplayClientRegistry(IFidsDbContextFactory dbFactory, IInterfaceSettingsManager interfaceSettings) : IDisplayClientRegistry
{
    private readonly ConcurrentDictionary<string, Task<IReadOnlyList<DisplayClient>>> _byTenant = new(StringComparer.OrdinalIgnoreCase);

    public async Task<DisplayClient?> FindByNameAsync(string tenantId, string name, CancellationToken ct)
    {
        var task = _byTenant.GetOrAdd(tenantId, id => LoadAsync(id, ct));
        IReadOnlyList<DisplayClient> clients;
        try
        {
            clients = await task;
        }
        catch
        {
            _byTenant.TryRemove(new KeyValuePair<string, Task<IReadOnlyList<DisplayClient>>>(tenantId, task));
            throw;
        }

        return clients.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    public void Invalidate(string tenantId) => _byTenant.TryRemove(tenantId, out _);

    private async Task<IReadOnlyList<DisplayClient>> LoadAsync(string tenantId, CancellationToken ct)
    {
        var connectionString = await interfaceSettings.FindAsync(tenantId, TenantInterfaceSettingConst.FidsConnectionStringKey, ct)
            ?? throw new InvalidOperationException($"No '{TenantInterfaceSettingConst.FidsConnectionStringKey}' configured for tenant '{tenantId}'.");
        await using var db = dbFactory.Create(connectionString);
        return await db.DisplayClientSet.AsNoTracking().Where(c => c.IsActive).ToListAsync(ct);
    }
}
