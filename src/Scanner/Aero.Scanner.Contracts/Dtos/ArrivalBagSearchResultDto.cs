using Aero.Scanner.Contracts.Enums;

namespace Aero.Scanner.Contracts.Dtos;

/// <summary>
/// One arrival bag found by tag number; <see cref="BagId"/> is what unload acts on.
/// </summary>
public sealed record ArrivalBagSearchResultDto(
    long BagId,
    string TagNumber,
    string PassengerName,
    int FlightId,
    string AirlineCode,
    string FlightNumber,
    string FlightIataDate,
    string Origin,
    ArrivalBaggageStatus Status,
    string? WeightKg,
    BaggageClass Class);
