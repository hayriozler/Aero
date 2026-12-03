namespace Aero.Shared.Contracts.Tenancy;

public sealed record TenantInterfaceSettingInfo(string Key, string Value, bool IsEncrypted = false);
