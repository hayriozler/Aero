namespace Aero.Fids.Domain;

public sealed record ConnectedClientInfo(
    string TenantId, string Name, string Type,
    string? Location, string? BankName, int? BankPosition, DateTimeOffset ConnectedAt,
    // True for a screen that shows the airport's language, which rotation changes; false for one that asked for its own.
    bool FollowsLanguage = false);
