namespace Aero.Flight.Contracts.Responses.Metadatas;

public sealed record GateStatusResponse(string Code, string? Description, bool IsDefault, bool IsOpenValue, bool IsCloseValue);
