namespace Aero.Fids.Contracts.Responses;

public sealed record FidsUserResponse(int Id, string Username, IReadOnlyList<string> Roles, bool IsActive);
