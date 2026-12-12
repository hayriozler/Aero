namespace Aero.Fids.Contracts.Requests;

// ScreenDesignId: the tenant's screen design this client shows; null for the tenant's default for its type.
// Language: the language of its screens (the code of one of the airport's languages); null for the tenant's default language.
public sealed record DisplayClientRequest(
    string Name, string Type, string? ResourceCode, string? Location, int ScreenCount = 1, bool IsActive = true, long? ScreenDesignId = null, string? Language = null);
