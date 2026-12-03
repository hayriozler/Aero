using Aero.Shared.Contracts.Tenancy;

namespace Aero.Shared.Application.Tenancy;

public interface ITenantContext
{
    string TenantId { get; }
    string HomeAirportCode { get; }

    // The interfaces and settings of the resolved tenant. Each service reads its own keys,
    // for example TenantInterfaceSettingConst.FlightConnectionStringKey.
    IReadOnlyList<TenantInterfaceInfo> Interfaces { get; }
    bool IsResolved { get; }

    string? FindSetting(string key);

    // Throws when no tenant is resolved or the setting is missing.
    string GetSetting(string key);
    void Set(TenantInfo tenant);
}
