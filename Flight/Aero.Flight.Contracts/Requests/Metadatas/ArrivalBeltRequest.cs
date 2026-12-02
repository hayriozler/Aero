namespace Aero.Flight.Contracts.Requests.Metadatas;

public sealed record ArrivalBeltRequest(
    string Code, string? TerminalCode, string? Description, int? Capacity);
