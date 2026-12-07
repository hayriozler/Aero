namespace Aero.Fids.Contracts.Responses;

public sealed record DisplayClientResponse(
    long Id, string Name, string Type, string? ResourceCode, string? Location, int ScreenCount, bool IsActive, long? ScreenDesignId = null, string? Language = null);
