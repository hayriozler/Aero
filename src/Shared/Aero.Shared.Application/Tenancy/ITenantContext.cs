using Aero.Shared.Contracts.Tenancy;

namespace Aero.Shared.Application.Tenancy;

public interface ITenantContext
{
    string TenantId { get; }
    bool IsResolved { get; }
    string? GetSettingValue(string key);
    Task<string?> GetSettingValueAsync(string key, CancellationToken cancellationToken = default);
    void Set(TenantInfo tenant);
}
