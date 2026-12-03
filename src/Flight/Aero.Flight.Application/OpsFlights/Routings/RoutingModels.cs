using Aero.Flight.Contracts.Requests.Flights;
using FluentValidation;

namespace Aero.Flight.Application.OpsFlights.Routings;

public sealed class RoutingRequestValidator : AbstractValidator<OpsRoutingRequest>
{
    public RoutingRequestValidator() => RuleFor(x => x.AirportCode).NotEmpty().MaximumLength(4);
}
