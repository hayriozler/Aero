using Aero.Fids.Application.Persistence;
using Aero.Shared.Application.Managers;
using Aero.Shared.Contracts.Tenancy;
using Microsoft.EntityFrameworkCore;
using System.Collections.Concurrent;

namespace Aero.Fids.Application.FieldMappings;

public sealed class FieldMappingRegistry(IFidsDbContextFactory dbFactory, IInterfaceSettingsManager interfaceSettings) : IFieldMappingRegistry
{
    private readonly ConcurrentDictionary<string, Task<FlightFieldMapper>> _byTenant = new(StringComparer.OrdinalIgnoreCase);

    public async Task<FlightFieldMapper> GetMapperAsync(string tenantId, CancellationToken ct)
    {
        var task = _byTenant.GetOrAdd(tenantId, id => LoadAsync(id, ct));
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

    private async Task<FlightFieldMapper> LoadAsync(string tenantId, CancellationToken ct)
    {
        var connectionString = await interfaceSettings.FindAsync(tenantId, TenantInterfaceSettingConst.FidsConnectionStringKey, ct)
            ?? throw new InvalidOperationException($"No '{TenantInterfaceSettingConst.FidsConnectionStringKey}' configured for tenant '{tenantId}'.");
        await using var db = dbFactory.Create(connectionString);
        var mappings = await db.FieldMappingSet.AsNoTracking().ToListAsync(ct);
        return FlightFieldMapper.Build(mappings);
    }
}
