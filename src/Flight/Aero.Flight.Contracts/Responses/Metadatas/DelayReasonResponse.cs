namespace Aero.Flight.Contracts.Responses.Metadatas;

public sealed record DelayReasonResponse(string Code, string? AlphabeticCode, string? Description);
