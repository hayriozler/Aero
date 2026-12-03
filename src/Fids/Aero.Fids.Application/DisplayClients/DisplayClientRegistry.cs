using Aero.Fids.Application.Persistence;
using Aero.Fids.Domain.Boards;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Domain;
using Microsoft.EntityFrameworkCore;
using System.Collections.Concurrent;

namespace Aero.Fids.Application.DisplayClients;

public sealed class DisplayClientRegistry(IFidsDbContextFactory dbFactory, ITenantContext tenantContext) : IDisplayClientRegistry
{
    private readonly ConcurrentDictionary<string, Task<IReadOnlyList<DisplayClient>>> _byTenant = new(StringComparer.OrdinalIgnoreCase);

    public async Task<DisplayClient?> FindByNameAsync(string tenantId, string name, CancellationToken ct)
    {
        var task = _byTenant.GetOrAdd(tenantId, id => LoadAsync(ct));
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

    private async Task<IReadOnlyList<DisplayClient>> LoadAsync(CancellationToken ct)
    {
        var connectionString = await tenantContext.GetSettingValueAsync(TenantInterfaceSettingConst.FidsConnectionStringKey, ct)
            ?? throw new InvalidOperationException($"No '{TenantInterfaceSettingConst.FidsConnectionStringKey}' configured for tenant '{tenantContext.TenantId}'.");
        await using var db = dbFactory.Create(connectionString);
        return await db.DisplayClientSet.AsNoTracking().Where(c => c.IsActive).ToListAsync(ct);
    }
}
