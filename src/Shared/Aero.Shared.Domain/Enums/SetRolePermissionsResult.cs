namespace Aero.Shared.Domain.Enums;

public enum SetRolePermissionsStatus { Updated, RoleNotFound, Protected, UnknownPermissions }

/// <summary>Outcome of replacing a role's permissions. <see cref="UnknownCodes"/> is set when the status is UnknownPermissions.</summary>
public sealed record SetRolePermissionsResult(SetRolePermissionsStatus Status, IReadOnlyList<string>? UnknownCodes = null);
