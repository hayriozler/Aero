using Aero.Scanner.Contracts.Enums;

namespace Aero.Scanner.Contracts.Dtos;

/// <summary>
/// One departure bag found by tag number. The same tag number can exist on several flights, so a search returns a list;
/// <see cref="BagId"/> is what unload and force load act on.
/// </summary>
public sealed record BagSearchResultDto(
    long BagId,
    string TagNumber,
    string PassengerName,
    int FlightId,
    string AirlineCode,
    string FlightNumber,
    string FlightIataDate,
    string Destination,
    DepartureBaggageStatus Status,
    string? WeightKg,
    BaggageClass Class);
