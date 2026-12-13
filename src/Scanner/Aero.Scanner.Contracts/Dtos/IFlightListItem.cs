namespace Aero.Scanner.Contracts.Dtos;

/// <summary>What a row of a flight list has in both directions.</summary>
public interface IFlightListItem<TStatus> where TStatus : struct, Enum
{
    int Id { get; }
    string AirlineCode { get; }
    string FlightNumber { get; }
    string FlightIataDate { get; }
    string Destination { get; }
    DateTime OperationDateTime { get; }
    TStatus Status { get; }
    string? HandlingCompanyCode { get; }
}
