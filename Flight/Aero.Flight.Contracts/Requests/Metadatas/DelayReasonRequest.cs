namespace Aero.Flight.Contracts.Requests.Metadatas;

public sealed record DelayReasonRequest(string Code, string? AlphabeticCode, string? Description, string? Comment);
