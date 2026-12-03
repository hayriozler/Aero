namespace Aero.Shared.Contracts.Tenancy;

public sealed record TenantInfo(string Id, string Name, string HomeAirport, bool IsActive, IReadOnlyList<TenantInterfaceInfo> TenantInterfaces);
