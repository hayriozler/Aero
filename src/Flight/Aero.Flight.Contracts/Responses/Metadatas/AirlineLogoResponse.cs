namespace Aero.Flight.Contracts.Responses.Metadatas;

public sealed record AirlineLogoResponse(int Id, string AirlineCode, string Name, string ContentType, int SizeBytes);
