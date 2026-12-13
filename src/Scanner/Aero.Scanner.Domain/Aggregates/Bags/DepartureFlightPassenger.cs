using Aero.Scanner.Domain.Aggregates.Flights;
using Aero.Scanner.Domain.Enums;
using Aero.Scanner.Domain.Interfaces;
using Aero.Shared.Domain;

namespace Aero.Scanner.Domain.Aggregates.Bags;

public sealed class DepartureFlightPassenger : Entity, IFlightPassenger
{
    private readonly List<IBag> _bags = [];
    public DepartureFlight Flight { get; private set; } = default!;
    public PassengerStatus PassengerStatus { get; private set; } = PassengerStatus.None;
    private DepartureFlightPassenger() { }
    public static DepartureFlightPassenger Create(int flightId, string passengerName,
        string? securityNumber,
        string? sequenceNumber,
        string destination,
        bool isTransfer,
        string? seat,
        PassengerStatus passengerStatus = PassengerStatus.None
        ) => new()
        {
            FlightId = flightId,
            PassengerName = passengerName,
            SecurityNumber = securityNumber,
            SequenceNumber = sequenceNumber,
            Destination = destination,
            IsOnward = isTransfer,
            Seat = seat,
            PassengerStatus = passengerStatus
        };

    /// <summary>
    /// Applies what a baggage message says about the passenger. A value the message does not carry keeps the current one, and the
    /// security and sequence numbers are only filled in while empty, because each is unique within the flight.
    /// </summary>
    public void ApplyMessage(string? securityNumber, string? sequenceNumber, string? seat, string destination, bool isOnward)
    {
        if (SecurityNumber is null && !string.IsNullOrWhiteSpace(securityNumber)) SecurityNumber = securityNumber;
        if (SequenceNumber is null && !string.IsNullOrWhiteSpace(sequenceNumber)) SequenceNumber = sequenceNumber;
        if (!string.IsNullOrWhiteSpace(seat)) Seat = seat;
        if (!string.IsNullOrWhiteSpace(destination)) Destination = destination;
        IsOnward = isOnward;
    }

    public int FlightId { get; private set; }
    public string? SecurityNumber { get; private set; }
    public string? SequenceNumber { get; private set; }
    public string? Seat { get; private set; }
    public string PassengerName { get; private set; } = default!;
    public string Destination { get; private set; } = default!;
    /// <summary>Replaces the numbers a correction carries; see PassengerMatching.</summary>
    public void CorrectNumbers(string? securityNumber, string? sequenceNumber)
    {
        SecurityNumber = securityNumber ?? SecurityNumber;
        SequenceNumber = sequenceNumber ?? SequenceNumber;
    }
    public void AddBag(IBag bag) => _bags.Add(bag);
    public void AddRangeBag(IBag[] bags) => _bags.AddRange(bags);
    public IReadOnlyList<IBag> Bags => _bags.AsReadOnly();

    public int Id { get; private set; }
    public bool IsOnward { get; private set; } = false;
}
