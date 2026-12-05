namespace Aero.Fids.Contracts.Requests;

// ScreenDesignId: the tenant's screen design this client shows; null for the tenant's default for its type.
public sealed record DisplayClientRequest(
    string Name, string Type, string? ResourceCode, string? Location, int ScreenCount = 1, bool IsActive = true, long? ScreenDesignId = null);
