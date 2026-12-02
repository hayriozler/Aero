namespace Aero.Flight.Contracts.Responses.Metadatas;

public sealed record FlightStatusResponse(
    string Code, string? Description, bool IsUpdatable);
