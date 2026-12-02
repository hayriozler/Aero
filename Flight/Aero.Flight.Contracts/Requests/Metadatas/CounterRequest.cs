namespace Aero.Flight.Contracts.Requests.Metadatas;

public sealed record CounterRequest(string Code, string? TerminalCode, string? Description, int? Capacity);
