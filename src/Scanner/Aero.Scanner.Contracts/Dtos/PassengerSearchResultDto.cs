namespace Aero.Scanner.Contracts.Dtos;

/// <summary>A departure passenger found by name, with the flight and the number of bags on the passenger.</summary>
public sealed record PassengerSearchResultDto(
    int Id,
    string PassengerName,
    string? SequenceNumber,
    string? Seat,
    int FlightId,
    string AirlineCode,
    string FlightNumber,
    string FlightIataDate,
    string Destination,
    string PassengerStatus,
    int BagCount);
