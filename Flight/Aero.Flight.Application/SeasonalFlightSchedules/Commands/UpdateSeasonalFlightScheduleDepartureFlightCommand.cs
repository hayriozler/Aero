using Aero.Flight.Contracts.SeasonalFlightSchedules;

namespace Aero.Flight.Application.SeasonalFlightSchedules.Commands;

public sealed record UpdateSeasonalFlightScheduleDepartureFlightCommand(int Id, SeasonalFlightScheduleDepartureFlightRequest Request);
