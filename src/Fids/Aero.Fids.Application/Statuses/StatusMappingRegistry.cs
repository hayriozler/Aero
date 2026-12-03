using Aero.Fids.Application.Persistence;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Domain;
using Microsoft.EntityFrameworkCore;
using System.Collections.Concurrent;

namespace Aero.Fids.Application.Statuses;

public sealed class StatusMappingRegistry(IFidsDbContextFactory dbFactory, ITenantContext tenantContext) : IStatusMappingRegistry
{
    private readonly ConcurrentDictionary<string, Task<StatusMapper>> _byTenant = new(StringComparer.OrdinalIgnoreCase);

    public async Task<StatusMapper> GetMapperAsync(string tenantId, CancellationToken ct)
    {
        var task = _byTenant.GetOrAdd(tenantId, id => LoadAsync(ct));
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

    private async Task<StatusMapper> LoadAsync(CancellationToken ct)
    {
        var connectionString = await tenantContext.GetSettingValueAsync(TenantInterfaceSettingConst.FidsConnectionStringKey, ct)
            ?? throw new InvalidOperationException($"No '{TenantInterfaceSettingConst.FidsConnectionStringKey}' configured for tenant '{tenantContext.TenantId}'.");
        await using var db = dbFactory.Create(connectionString);
        var mappings = await db.StatusMappingSet.AsNoTracking().ToListAsync(ct);
        return StatusMapper.Build(mappings);
    }
}
