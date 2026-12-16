using Aero.Flight.Contracts.Responses.Flights;

namespace Aero.Flight.Application.OpsFlights.Commands;

public enum UpdateFlightOutcome { Updated, NotFound, DuplicateFlight, UnknownAirline }

public sealed record UpdateFlightResult(UpdateFlightOutcome Outcome, FlightResponse? Flight);
