using System.Globalization;
using Aero.Scanner.Domain.Aggregates.Companies;
using Aero.Scanner.Domain.Aggregates.Reconciliations;
using Aero.Scanner.Domain.Enums;
using Aero.Scanner.Domain.Interfaces;
using Aero.Shared.Domain;

namespace Aero.Scanner.Domain.Aggregates.Flights;

public sealed class ArrivalFlight : Entity<int>, IFlight
{
    public string OriginAirport { get; private set; } = string.Empty;
    public string PreviousAirport { get; private set; } = string.Empty;
    public string? Carousel { get; private set; }

    public ArrivalFlightStatus FlightStatus { get; private set; }

    private readonly List<ArrivalFlightReconciliation> _reconciliationRecords = [];


    public string RemoteSystemId { get; private set; } = default!;

    public string AirlineCode { get; private set; } = default!;

    public string FlightNumber { get; private set; } = default!;

    public DateTime ScheduledDateTime { get; private set; }

    public DateTime? EstimatedDateTime { get; private set; }

    public DateTime? ActualDateTime { get; private set; }

    public DateOnly? FlightLocalDate { get; private set; }

    public string FlightIataDate { get; private set; } = default!;

    // Domestic, international or another type of the route, worked out by the flight system from the routing; null until it says.
    public string? CountryType { get; private set; }

    public string? Terminal { get; private set; }

    public string? Registration { get; private set; }

    public string? ParkingPosition { get; private set; }

    public int TotalPassengers { get; private set; }

    public string? HandlingCompanyCode { get; private set; }

    public Company? HandlingCompany { get; private set; }

    private ArrivalFlight() { }
    public static ArrivalFlight Create(
        string remoteSystemId,
        string airlineCode,
        string flightNumber,
        string previousAirport,
        string originAirport,
        DateTime scheduledDateTime,
        DateOnly flightLocalDate,
        DateTime? estimatedDateTime)
    {
        ArrivalFlight arrivalFlight = new()
        {
            PreviousAirport = previousAirport,
            OriginAirport = originAirport
        };
        arrivalFlight.SetRemoteSystemId(remoteSystemId);
        arrivalFlight.SetFlightData(airlineCode, flightNumber);
        arrivalFlight.SetOperationsDateTime(scheduledDateTime, flightLocalDate, estimatedDateTime);
        arrivalFlight.SetFlightStatus(ArrivalFlightStatus.Scheduled);
        return arrivalFlight;
    }

    public void SetFlightStatus(ArrivalFlightStatus flightStatus) => FlightStatus = flightStatus;
    // The baggage belt(s) of the flight, as codes separated by commas; null when it has none.
    public void SetCarousel(string? carousel) => Carousel = carousel;

    public void SetRoute(string previousAirport, string originAirport)
    {
        PreviousAirport = previousAirport;
        OriginAirport = originAirport;
    }
    public void SetHandlingCompany(string? handlingCode) => HandlingCompanyCode = handlingCode;
    public void SetFlightData(string airlineCode, string flightNumber)
    {
        AirlineCode = airlineCode;
        var number = FlightNumbers.Canonical(airlineCode, flightNumber);
        FlightNumber = number.Length <= FlightNumbers.MaxLength ? number : number[..FlightNumbers.MaxLength];
    }
    public void SetRemoteSystemId(string remoteSystemId) => RemoteSystemId = remoteSystemId;
    public void SetOperationsDateTime(DateTime scheduledDateTime, DateOnly flightLocalDate, DateTime? estimatedDateTime)
    {
        ScheduledDateTime = scheduledDateTime;
        SetFlightLocalDate(flightLocalDate);
        EstimatedDateTime = estimatedDateTime;
    }
    public void SetFlightLocalDate(DateOnly flightLocalDate)
    {
        FlightLocalDate = flightLocalDate;
        FlightIataDate = flightLocalDate.ToString("ddMMM", CultureInfo.InvariantCulture).ToUpperInvariant();
    }
    public void SetParkingPosition(string parkingPosition) => ParkingPosition = parkingPosition;
    public void SetRegistration(string registration) => Registration = registration;
    public void SetCountryType(string? countryType) => CountryType = countryType;
    public void SetTerminal(string terminal) => Terminal = terminal;
    public void SetActualDateTime(DateTime actualDateTime) => ActualDateTime = actualDateTime;
    public string Destination => PreviousAirport == OriginAirport ? OriginAirport : $"{OriginAirport}/{PreviousAirport}";

    public IReadOnlyList<ArrivalFlightReconciliation> ReconciliationRecords => _reconciliationRecords.AsReadOnly();

    public ArrivalFlightReconciliation? LatestReconciliation =>
        _reconciliationRecords.Count > 0
            ? _reconciliationRecords.OrderByDescending(r => r.SnapshotAt).First()
            : null;


}
