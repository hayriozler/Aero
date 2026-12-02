namespace Aero.Flight.Contracts.Responses.Metadatas;

public sealed record AirportImageResponse(int Id, string AirportCode, string ContentType, int SizeBytes, int DisplayOrder);
