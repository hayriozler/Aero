namespace Aero.Flight.Application.OpsFlights.Commands;

public sealed record DeleteDepartureFlightCommand(long Id, bool DeleteLinkedFlight = false);
