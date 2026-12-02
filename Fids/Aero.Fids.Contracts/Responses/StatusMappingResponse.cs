namespace Aero.Fids.Contracts.Responses;

public sealed record StatusMappingResponse(long Id, string Dimension, string? FlightType, string ExternalValue, string InternalValue);
