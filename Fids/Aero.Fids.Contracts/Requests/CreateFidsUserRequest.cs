namespace Aero.Fids.Contracts.Requests;

public sealed record CreateFidsUserRequest(string Username, string Password, IReadOnlyList<string> Roles);
