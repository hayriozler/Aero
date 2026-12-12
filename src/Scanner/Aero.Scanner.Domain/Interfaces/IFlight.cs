using Aero.Scanner.Domain.Aggregates.Companies;

namespace Aero.Scanner.Domain.Interfaces;

public interface IFlight
{
    string RemoteSystemId { get; }

    string AirlineCode { get; }

    string FlightNumber { get; }

    DateTime ScheduledDateTime { get; }

    DateTime? EstimatedDateTime { get; }

    DateTime? ActualDateTime { get; }

    /// <summary>The date of <see cref="ScheduledDateTime"/> at the station, the date messages carry; null only on a row not yet backfilled.</summary>
    DateOnly? FlightLocalDate { get; }

    /// <summary><see cref="FlightLocalDate"/> as ddMMM, for example 12NOV.</summary>
    string FlightIataDate { get; }

    string? CountryType { get; }

    string? Terminal { get; }

    string? Registration { get; }

    string? ParkingPosition { get; }

    int TotalPassengers { get; }

    string? HandlingCompanyCode { get; }

    Company? HandlingCompany { get; }

    void SetHandlingCompany(string handlingCode);
    void SetFlightData(string airlineCode, string flightNumber);
    void SetRemoteSystemId(string remoteSystemId);
    void SetOperationsDateTime(DateTime scheduledDateTime, DateOnly flightLocalDate, DateTime? estimatedDateTime);
    void SetFlightLocalDate(DateOnly flightLocalDate);
    void SetParkingPosition(string parkingPosition);
    void SetRegistration(string registration);
    void SetCountryType(string? countryType);
    void SetTerminal(string terminal);
    void SetActualDateTime(DateTime actualDateTime);

}
