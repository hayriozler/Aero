namespace Aero.Flight.Contracts.Requests.Metadatas;

public sealed record DepartureBeltRequest(
    string Code, string? TerminalCode, string? Description, int? Capacity);
