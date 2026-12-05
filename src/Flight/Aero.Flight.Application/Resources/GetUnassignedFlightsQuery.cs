using Aero.Flight.Application.OpsFlights.Queries;

namespace Aero.Flight.Application.Resources;

public sealed record GetUnassignedFlightsQuery(string ResourceType, DateOnly FromDate, DateOnly ToDate, FlightFilter? Filter = null);

public sealed record UnassignedFlightItem(long FlightId, string Direction, string FlightCode, DateTimeOffset ScheduledTime);
