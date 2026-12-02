namespace Aero.Flight.Contracts.Responses.Metadatas;

public sealed record DepartureBeltStatusResponse(string Code, string Description, bool IsDefault, bool IsOpenValue, bool IsCloseValue);
