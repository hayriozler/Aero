namespace Aero.Flight.Contracts.Responses.Metadatas;

public sealed record DepartureBeltResponse(string Code, string? TerminalCode, string? Description, int? Capacity);
