namespace Aero.Flight.Contracts.Responses.Metadatas;

public sealed record CounterResponse(string Code, string? TerminalCode, string? Description, int? Capacity);
