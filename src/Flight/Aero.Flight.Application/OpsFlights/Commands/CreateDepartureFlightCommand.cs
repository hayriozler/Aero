using Aero.Flight.Contracts.Requests.Flights;

namespace Aero.Flight.Application.OpsFlights.Commands;

public sealed record CreateDepartureFlightCommand(DepartureCreateRequest Request);
