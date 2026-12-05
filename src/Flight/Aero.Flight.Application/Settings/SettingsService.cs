using Aero.Flight.Contracts.Settings;
using Aero.Shared.Application.Managers;
using Aero.Shared.Application.Persistence;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Aero.Flight.Application.Settings;

public enum SettingSaveStatus { Saved, NotFound, ReadOnly, Invalid, Duplicate }

public sealed record SettingSaveResult(SettingSaveStatus Status, SettingResponse? Setting = null, string? Error = null);

public interface ISettingsService
{
    Task<IReadOnlyList<SettingResponse>> ListAsync(CancellationToken ct);
    Task<SettingSaveResult> CreateAsync(SettingRequest request, CancellationToken ct);
    Task<SettingSaveResult> UpdateAsync(string name, SettingRequest request, CancellationToken ct);
    Task<SettingSaveResult> DeleteAsync(string name, CancellationToken ct);
}

public sealed class SettingsService(IDataStoreContext db, IMemoryCache cache, ITenantContext tenant) : ISettingsService
{
    public async Task<IReadOnlyList<SettingResponse>> ListAsync(CancellationToken ct) =>
        [.. (await db.Query<AeroConfiguration>().AsNoTracking()
            .OrderBy(c => c.ConfigurationName)
            .ToListAsync(ct))
            .Select(ToResponse)];

    public async Task<SettingSaveResult> CreateAsync(SettingRequest request, CancellationToken ct)
    {
        var name = request.Name?.Trim();
        var value = request.Value?.Trim();
        var type = NullIfBlank(request.ConfigType)?.ToLowerInvariant();
        var description = NullIfBlank(request.Description);

        var error = SettingValidator.ValidateName(name) ?? SettingValidator.ValidateType(type)
            ?? SettingValidator.ValidateValue(type, value) ?? SettingValidator.ValidateDescription(description);
        if (error is not null)
            return Invalid(error);

        if (await db.Query<AeroConfiguration>().AnyAsync(c => c.ConfigurationName == name, ct))
            return new SettingSaveResult(SettingSaveStatus.Duplicate, Error: $"A setting named {name} already exists.");

        var row = AeroConfiguration.Create(name!, value, type);
        if (description is not null)
            row.UpdateDescription(description);
        db.AddEntity(row);
        await db.SaveChangesAsync(ct);
        Invalidate(row.ConfigurationName);

        return new SettingSaveResult(SettingSaveStatus.Saved, ToResponse(row));
    }

    public async Task<SettingSaveResult> UpdateAsync(string name, SettingRequest request, CancellationToken ct)
    {
        var row = await db.Query<AeroConfiguration>().FirstOrDefaultAsync(c => c.ConfigurationName == name, ct);
        if (row is null)
            return new SettingSaveResult(SettingSaveStatus.NotFound);
        if (!row.IsUpdateable)
            return new SettingSaveResult(SettingSaveStatus.ReadOnly, Error: "This setting cannot be changed.");

        var value = request.Value?.Trim();
        var type = NullIfBlank(request.ConfigType)?.ToLowerInvariant();
        var description = NullIfBlank(request.Description);

        var error = SettingValidator.ValidateType(type, row.ConfigType) ?? SettingValidator.ValidateValue(type, value)
            ?? SettingValidator.ValidateDescription(description);
        if (error is not null)
            return Invalid(error);

        row.UpdateValue(value ?? string.Empty);
        row.UpdateType(type);
        row.UpdateDescription(description);
        await db.SaveChangesAsync(ct);
        Invalidate(name);

        return new SettingSaveResult(SettingSaveStatus.Saved, ToResponse(row));
    }

    public async Task<SettingSaveResult> DeleteAsync(string name, CancellationToken ct)
    {
        var row = await db.Query<AeroConfiguration>().FirstOrDefaultAsync(c => c.ConfigurationName == name, ct);
        if (row is null)
            return new SettingSaveResult(SettingSaveStatus.NotFound);
        if (!row.IsUpdateable)
            return new SettingSaveResult(SettingSaveStatus.ReadOnly, Error: "This setting cannot be deleted.");

        db.RemoveEntity(row);
        await db.SaveChangesAsync(ct);
        Invalidate(name);

        return new SettingSaveResult(SettingSaveStatus.Saved);
    }

    private void Invalidate(string name)
    {
        cache.Remove(AeroConfigManager.NameCacheKey(tenant.TenantId, name));

        for (var dot = name.IndexOf('.'); dot >= 0; dot = name.IndexOf('.', dot + 1))
            cache.Remove(AeroConfigManager.PrefixCacheKey(tenant.TenantId, name[..(dot + 1)]));
    }

    private static SettingSaveResult Invalid(string error) => new(SettingSaveStatus.Invalid, Error: error);

    private static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static SettingResponse ToResponse(AeroConfiguration c) =>
        new(c.ConfigurationName, c.Description, c.Value, c.ConfigType, c.IsVisible, c.IsUpdateable);
}
