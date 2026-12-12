using System.Collections.Concurrent;
using Aero.Fids.Application.Persistence;
using Aero.Fids.Domain.Settings;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Domain;
using Microsoft.EntityFrameworkCore;

namespace Aero.Fids.Application.Languages;

public sealed class ScreenLanguageRegistry(IFidsDbContextFactory dbFactory, ITenantStore tenantStore) : IScreenLanguageRegistry
{
    private readonly ConcurrentDictionary<string, Task<TenantScreenLanguages>> _byTenant = new(StringComparer.OrdinalIgnoreCase);

    public async Task<TenantScreenLanguages> GetAsync(string tenantId, CancellationToken ct)
    {
        // The load is shared by every caller, so one caller giving up must not cancel it for the others.
        var task = _byTenant.GetOrAdd(tenantId, id => LoadAsync(id, CancellationToken.None));
        try
        {
            return await task.WaitAsync(ct);
        }
        catch when (task.IsFaulted || task.IsCanceled)
        {
            _byTenant.TryRemove(new KeyValuePair<string, Task<TenantScreenLanguages>>(tenantId, task));
            throw;
        }
    }

    public void Invalidate(string tenantId) => _byTenant.TryRemove(tenantId, out _);

    private async Task<TenantScreenLanguages> LoadAsync(string tenantId, CancellationToken ct)
    {
        var connectionString = await tenantStore.GetRequiredSettingValueAsync(tenantId, TenantInterfaceSettingConst.FidsConnectionStringKey, ct);
        await using var db = dbFactory.Create(connectionString);
        var languages = await db.ScreenLanguageSet.AsNoTracking().ToListAsync(ct);
        var translations = await db.ScreenTranslationSet.AsNoTracking().ToListAsync(ct);
        var settings = await db.FidsSettingSet.AsNoTracking()
            .Where(s => s.Key == FidsSettingKeys.DefaultLanguage || s.Key == FidsSettingKeys.LanguageRotation)
            .ToDictionaryAsync(s => s.Key, s => s.Value, ct);
        return new TenantScreenLanguages(
            languages, translations, settings.GetValueOrDefault(FidsSettingKeys.DefaultLanguage),
            LanguageRotationJson.Read(settings.GetValueOrDefault(FidsSettingKeys.LanguageRotation)));
    }
}
