using Aero.Shared.Contracts.Tenancy;

namespace Aero.Shared.Application.Tenancy;

public sealed class TenantContext : ITenantContext
{
    private TenantInfo? _tenant;

    public string TenantId => _tenant?.Id ?? string.Empty;

    public string HomeAirportCode => _tenant?.HomeAirport ?? string.Empty;

    public IReadOnlyList<TenantInterfaceInfo> Interfaces => _tenant?.TenantInterfaces ?? [];

    public bool IsResolved => _tenant is not null;

    public string? FindSetting(string key) => _tenant?.FindSetting(key);

    public string GetSetting(string key)
        => (_tenant ?? throw new InvalidOperationException("No tenant has been resolved for the current scope."))
            .GetSetting(key);

    public void Set(TenantInfo tenant) => _tenant = tenant;
}
