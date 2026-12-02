namespace Aero.Flight.Contracts.Responses.Metadatas;

public sealed record AirlineContactResponse(int Id, string AirlineCode, string ContactType, string Value);
