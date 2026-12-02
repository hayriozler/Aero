namespace Aero.Flight.Contracts.Requests.Metadatas;

public sealed record RunwayRequest(string Code, string? Name, decimal? Length, decimal? Width);
