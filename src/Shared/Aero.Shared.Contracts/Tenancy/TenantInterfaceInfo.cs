namespace Aero.Shared.Contracts.Tenancy;

public sealed record TenantInterfaceInfo(string InterfaceCode, IReadOnlyList<TenantInterfaceSettingInfo> Settings);
