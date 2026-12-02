using Aero.Flight.Contracts.Responses.Flights;

namespace Aero.Flight.Application.OpsFlights.Commands;

public enum CreateFlightOutcome { Created, DuplicateFlight }

public sealed record CreateFlightResult(CreateFlightOutcome Outcome, FlightResponse? Flight);
