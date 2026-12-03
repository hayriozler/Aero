using Aero.Fids.Application.Persistence;
using Aero.Shared.Application.Managers;
using Aero.Shared.Contracts.Tenancy;
using Microsoft.EntityFrameworkCore;
using System.Collections.Concurrent;

namespace Aero.Fids.Application.Statuses;

public sealed class StatusMappingRegistry(IFidsDbContextFactory dbFactory, IInterfaceSettingsManager interfaceSettings) : IStatusMappingRegistry
{
    private readonly ConcurrentDictionary<string, Task<StatusMapper>> _byTenant = new(StringComparer.OrdinalIgnoreCase);

    public async Task<StatusMapper> GetMapperAsync(string tenantId, CancellationToken ct)
    {
        var task = _byTenant.GetOrAdd(tenantId, id => LoadAsync(id, ct));
        try
        {
            return await task;
        }
        catch
        {
            _byTenant.TryRemove(new KeyValuePair<string, Task<StatusMapper>>(tenantId, task));
            throw;
        }
    }

    public void Invalidate(string tenantId) => _byTenant.TryRemove(tenantId, out _);

    private async Task<StatusMapper> LoadAsync(string tenantId, CancellationToken ct)
    {
        var connectionString = await interfaceSettings.FindAsync(tenantId, TenantInterfaceSettingConst.FidsConnectionStringKey, ct)
            ?? throw new InvalidOperationException($"No '{TenantInterfaceSettingConst.FidsConnectionStringKey}' configured for tenant '{tenantId}'.");
        await using var db = dbFactory.Create(connectionString);
        var mappings = await db.StatusMappingSet.AsNoTracking().ToListAsync(ct);
        return StatusMapper.Build(mappings);
    }
}
