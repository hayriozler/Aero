namespace Aero.Flight.Contracts.Responses.Metadatas;

public sealed record ArrivalBeltResponse(string Code, string? TerminalCode, string? Description, int? Capacity);
