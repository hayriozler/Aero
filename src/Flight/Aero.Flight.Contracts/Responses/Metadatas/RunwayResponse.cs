namespace Aero.Flight.Contracts.Responses.Metadatas;

public sealed record RunwayResponse(string Code, string? Name, decimal? Length, decimal? Width);
