namespace Aero.Fids.Contracts.Requests;

public sealed record UpdateFidsUserRequest(IReadOnlyList<string> Roles, bool IsActive, string? NewPassword);
