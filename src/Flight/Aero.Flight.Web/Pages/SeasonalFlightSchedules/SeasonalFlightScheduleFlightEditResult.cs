using Aero.Flight.Contracts.SeasonalFlightSchedules;

namespace Aero.Flight.Web.Pages.SeasonalFlightSchedules;

public sealed record SeasonalFlightScheduleFlightEditResult(
    string Direction,
    SeasonalFlightScheduleArrivalFlightRequest? ArrivalRequest,
    SeasonalFlightScheduleDepartureFlightRequest? DepartureRequest);
