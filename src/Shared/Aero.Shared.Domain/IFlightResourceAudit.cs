namespace Aero.Shared.Domain;

// Audit rows of a flight resource keep the flight id, so history survives the resource being deleted.
public interface IFlightResourceAudit
{
    long? FlightId { get; set; }
}
