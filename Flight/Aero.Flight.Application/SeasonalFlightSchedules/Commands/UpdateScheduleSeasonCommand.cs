using Aero.Flight.Contracts.SeasonalFlightSchedules;

namespace Aero.Flight.Application.SeasonalFlightSchedules.Commands;

public sealed record UpdateScheduleSeasonCommand(string Code, ScheduleSeasonRequest Request);
