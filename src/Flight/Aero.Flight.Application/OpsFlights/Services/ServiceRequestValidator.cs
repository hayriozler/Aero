using FluentValidation;
using Aero.Flight.Contracts.Requests.Flights;

namespace Aero.Flight.Application.OpsFlights.Services;

public sealed class ServiceRequestValidator : AbstractValidator<FlightServiceRequest>
{
    public ServiceRequestValidator()
    {
        RuleFor(x => x.ServiceCode).NotEmpty().MaximumLength(10);
        RuleFor(x => x.AmountPlan).GreaterThanOrEqualTo(0).When(x => x.AmountPlan is not null);
        RuleFor(x => x.AmountActual).GreaterThanOrEqualTo(0).When(x => x.AmountActual is not null);
        RuleFor(x => x.HandlingAgentCode).MaximumLength(10);
        RuleFor(x => x.Comment).MaximumLength(500);
    }
}
