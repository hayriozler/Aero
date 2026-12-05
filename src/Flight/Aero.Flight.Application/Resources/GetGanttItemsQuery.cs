using Aero.Flight.Application.OpsFlights.Queries;

namespace Aero.Flight.Application.Resources;

// Filter: the Movements filters, so the Gantt shows the same flights.
public sealed record GetGanttItemsQuery(string ResourceType, DateOnly FromDate, DateOnly ToDate, FlightFilter? Filter = null);
