using Aero.Scanner.Domain.Aggregates.Flights;
using Aero.Scanner.Domain.Interfaces;
using Aero.Shared.Domain;

namespace Aero.Scanner.Domain.Aggregates.Bags;

public sealed class ArrivalFlightPassenger : Entity, IFlightPassenger
{
    private readonly List<IBag> _bags = [];
    private ArrivalFlightPassenger() { }
    public ArrivalFlight Flight { get; private set; } = default!;
    public static ArrivalFlightPassenger Create(int flightId, string passengerName,
        string? securityNumber,
        string? sequenceNumber,
        string destination,
        bool isTransfer,
        string? seat
        ) => new()
        {
            FlightId = flightId,
            PassengerName = passengerName,
            SecurityNumber = securityNumber,
            SequenceNumber = sequenceNumber,
            Destination = destination,
            IsTransfer = isTransfer,
            Seat = seat,


        };


    public int FlightId { get; private set; }
    public string? SecurityNumber { get; private set; }
    public string? SequenceNumber { get; private set; }
    public string? Seat { get; private set; }
    public string PassengerName { get; private set; } = default!;
    public string Destination { get; private set; } = default!;
    /// <summary>
    /// Takes over what a later bag message says about the passenger. A value it does not carry keeps the current one, and the
    /// security and sequence numbers are only filled in while empty, because each is unique within the flight.
    /// </summary>
    public void ApplyMessage(string? securityNumber, string? sequenceNumber, string? seat)
    {
        SecurityNumber ??= securityNumber;
        SequenceNumber ??= sequenceNumber;
        Seat = seat ?? Seat;
    }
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

    public bool IsTransfer { get; private set; } = false;
}
