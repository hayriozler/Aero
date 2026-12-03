
using Aero.Scanner.Contracts.Enums;

namespace Aero.Scanner.Contracts.Dtos;

public sealed record DepartureBagDto(
    long Id,
    int FlightPassengerId,
    string TagNumber,
    string AirlineCode,
    string FlightNumber,
    string FlightIataDate,
    string Destination,
    string? SecurityNumber,
    string? SequenceNumber,
    string PassengerName,
    DepartureBaggageStatus DepartureBaggageStatus,
    string? WeightKg,
    BaggageClass Class,
    bool IsDeleted
    );
