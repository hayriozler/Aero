namespace Aero.Flight.Contracts.Requests.Metadatas;

public sealed record GateRequest(
    string Code, string? GateTypeCode, string? TerminalCode, string? Description,
    int? Capacity, bool HasLoadingBridge, bool HasPca);
