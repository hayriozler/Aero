namespace Aero.Flight.Application.Resources;

public sealed record GetGanttItemsQuery(string ResourceType, DateOnly FromDate, DateOnly ToDate);
