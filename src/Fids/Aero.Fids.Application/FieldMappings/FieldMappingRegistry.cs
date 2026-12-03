using Aero.Fids.Application.Persistence;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Domain;
using Microsoft.EntityFrameworkCore;
using System.Collections.Concurrent;

namespace Aero.Fids.Application.FieldMappings;

public sealed class FieldMappingRegistry(IFidsDbContextFactory dbFactory, ITenantContext tenantContext) : IFieldMappingRegistry
{
    private readonly ConcurrentDictionary<string, Task<FlightFieldMapper>> _byTenant = new(StringComparer.OrdinalIgnoreCase);

    public async Task<FlightFieldMapper> GetMapperAsync(string tenantId, CancellationToken ct)
    {
        var task = _byTenant.GetOrAdd(tenantId, id => LoadAsync(ct));
        try
        {
            return await task;
        }
        catch
        {
            _byTenant.TryRemove(new KeyValuePair<string, Task<FlightFieldMapper>>(tenantId, task));
            throw;
        }
    }

    public void Invalidate(string tenantId) => _byTenant.TryRemove(tenantId, out _);

    private async Task<FlightFieldMapper> LoadAsync(CancellationToken ct)
    {
        var connectionString = await tenantContext.GetSettingValueAsync(TenantInterfaceSettingConst.FidsConnectionStringKey, ct)
            ?? throw new InvalidOperationException($"No '{TenantInterfaceSettingConst.FidsConnectionStringKey}' configured for tenant '{tenantContext.TenantId}'.");
        await using var db = dbFactory.Create(connectionString);
        var mappings = await db.FieldMappingSet.AsNoTracking().ToListAsync(ct);
        return FlightFieldMapper.Build(mappings);
    }
}
