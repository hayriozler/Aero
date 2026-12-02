using Aero.Flight.Contracts.SeasonalFlightSchedules;

namespace Aero.Flight.Application.SeasonalFlightSchedules.Commands;

public sealed record UpdateSeasonalFlightScheduleArrivalFlightCommand(int Id, SeasonalFlightScheduleArrivalFlightRequest Request);
