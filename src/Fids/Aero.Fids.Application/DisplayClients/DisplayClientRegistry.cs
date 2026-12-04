using Aero.Fids.Application.Persistence;
using Aero.Fids.Domain.Boards;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Domain;
using Microsoft.EntityFrameworkCore;
using System.Collections.Concurrent;

namespace Aero.Fids.Application.DisplayClients;

public sealed class DisplayClientRegistry(IFidsDbContextFactory dbFactory, ITenantStore tenantStore) : IDisplayClientRegistry
{
    private readonly ConcurrentDictionary<string, Task<IReadOnlyList<DisplayClient>>> _byTenant = new(StringComparer.OrdinalIgnoreCase);

    public async Task<DisplayClient?> FindByNameAsync(string tenantId, string name, CancellationToken ct) =>
        (await GetActiveAsync(tenantId, ct)).FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));

    public async Task<int> GetBankSizeAsync(string tenantId, string bankName, CancellationToken ct) =>
        (await GetActiveAsync(tenantId, ct)).Count(c => string.Equals(c.BankName, bankName, StringComparison.OrdinalIgnoreCase));

    private async Task<IReadOnlyList<DisplayClient>> GetActiveAsync(string tenantId, CancellationToken ct)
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

        return clients;
    }

    public void Invalidate(string tenantId) => _byTenant.TryRemove(tenantId, out _);

    private async Task<IReadOnlyList<DisplayClient>> LoadAsync(string tenantId, CancellationToken ct)
    {
        var connectionString = await tenantStore.GetRequiredSettingValueAsync(tenantId, TenantInterfaceSettingConst.FidsConnectionStringKey, ct);
        await using var db = dbFactory.Create(connectionString);
        return await db.DisplayClientSet.AsNoTracking().Where(c => c.IsActive).ToListAsync(ct);
    }
}
