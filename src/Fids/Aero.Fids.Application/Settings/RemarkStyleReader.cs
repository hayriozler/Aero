using System.Text.Json;
using Aero.Fids.Application.Persistence;
using Aero.Fids.Domain.Settings;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Domain;
using Microsoft.EntityFrameworkCore;

namespace Aero.Fids.Application.Settings;

public interface IRemarkStyleReader
{
    /// <summary>The colour of every remark tone for the tenant: its saved colours over the defaults.</summary>
    Task<IReadOnlyDictionary<string, string>> GetAsync(string tenantId, CancellationToken ct);

    /// <summary>The seconds a screen shows each airport of a multi-airport route, for the tenant.</summary>
    Task<int> GetRouteRotationSecondsAsync(string tenantId, CancellationToken ct);
}

public sealed class RemarkStyleReader(IFidsDbContextFactory dbFactory, ITenantStore tenantStore) : IRemarkStyleReader
{
    public async Task<int> GetRouteRotationSecondsAsync(string tenantId, CancellationToken ct)
    {
        var connectionString = await tenantStore.GetRequiredSettingValueAsync(tenantId, TenantInterfaceSettingConst.FidsConnectionStringKey, ct);
        await using var db = dbFactory.Create(connectionString);
        var value = await db.FidsSettingSet.AsNoTracking()
            .Where(s => s.Key == FidsSettingKeys.RouteRotationSeconds)
            .Select(s => s.Value)
            .FirstOrDefaultAsync(ct);
        return RouteRotation.Parse(value);
    }

    public Task<IReadOnlyDictionary<string, string>> GetAsync(string tenantId, CancellationToken ct) =>
        ReadAsync(tenantId, FidsSettingKeys.RemarkColors, Merge, ct);

    private async Task<IReadOnlyDictionary<string, string>> ReadAsync(
        string tenantId, string key, Func<string?, IReadOnlyDictionary<string, string>> merge, CancellationToken ct)
    {
        var connectionString = await tenantStore.GetRequiredSettingValueAsync(tenantId, TenantInterfaceSettingConst.FidsConnectionStringKey, ct);
        await using var db = dbFactory.Create(connectionString);
        var json = await db.FidsSettingSet.AsNoTracking()
            .Where(s => s.Key == key)
            .Select(s => s.Value)
            .FirstOrDefaultAsync(ct);
        return merge(json);
    }

    public static IReadOnlyDictionary<string, string> Merge(string? json)
    {
        var colors = new Dictionary<string, string>(RemarkColors.Defaults);
        if (string.IsNullOrWhiteSpace(json))
            return colors;

        try
        {
            var saved = JsonSerializer.Deserialize<Dictionary<string, string>>(json) ?? [];
            foreach (var (tone, color) in saved)
                if (colors.ContainsKey(tone) && RemarkColors.IsValid(color))
                    colors[tone] = color;
        }
        catch (JsonException)
        {
            // A damaged setting must not take the screens down: they fall back to the defaults.
        }
        return colors;
    }
}
