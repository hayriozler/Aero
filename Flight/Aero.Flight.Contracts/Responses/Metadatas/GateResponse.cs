namespace Aero.Flight.Contracts.Responses.Metadatas;

public sealed record GateResponse(
    string Code, string? GateTypeCode, string? TerminalCode, string? Description,
    int? Capacity, bool HasLoadingBridge, bool HasPca);
