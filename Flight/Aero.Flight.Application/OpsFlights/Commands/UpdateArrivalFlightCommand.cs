using Aero.Flight.Contracts.Requests.Flights;

namespace Aero.Flight.Application.OpsFlights.Commands;

public sealed record UpdateArrivalFlightCommand(long Id, UpdateArrivalFlightRequest Request);
