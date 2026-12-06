using System.Text.Json;
using Aero.Fids.Application.Persistence;
using Aero.Fids.Domain.Settings;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Domain;
using Microsoft.EntityFrameworkCore;

namespace Aero.Fids.Application.Settings;

public interface IRemarkColorReader
{
    /// <summary>The colour of every remark tone for the tenant: its saved colours over the defaults.</summary>
    Task<IReadOnlyDictionary<string, string>> GetAsync(string tenantId, CancellationToken ct);
}

public sealed class RemarkColorReader(IFidsDbContextFactory dbFactory, ITenantStore tenantStore) : IRemarkColorReader
{
    public async Task<IReadOnlyDictionary<string, string>> GetAsync(string tenantId, CancellationToken ct)
    {
        var connectionString = await tenantStore.GetRequiredSettingValueAsync(tenantId, TenantInterfaceSettingConst.FidsConnectionStringKey, ct);
        await using var db = dbFactory.Create(connectionString);
        var json = await db.FidsSettingSet.AsNoTracking()
            .Where(s => s.Key == FidsSettingKeys.RemarkColors)
            .Select(s => s.Value)
            .FirstOrDefaultAsync(ct);
        return Merge(json);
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
