using Aero.Flight.Contracts.SeasonalFlightSchedules;
using FluentValidation;

namespace Aero.Flight.Application.SeasonalFlightSchedules.Validators;

public sealed class SeasonalFlightScheduleDepartureFlightRequestValidator : AbstractValidator<SeasonalFlightScheduleDepartureFlightRequest>
{
    public SeasonalFlightScheduleDepartureFlightRequestValidator()
    {
        RuleFor(x => x.ScheduleSeasonCode).NotEmpty().MaximumLength(15);
        RuleFor(x => x.AirlineCode).NotEmpty().MaximumLength(3);
        RuleFor(x => x.FlightNumber).NotEmpty().MaximumLength(10);
        RuleFor(x => x.DestinationAirportCode).NotEmpty().MaximumLength(4);
        RuleFor(x => x.NextAirportCode).MaximumLength(4);
        RuleFor(x => x.PeriodEnd).GreaterThanOrEqualTo(x => x.PeriodBegin);
    }
}
