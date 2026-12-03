using Aero.Flight.Contracts.Requests.Flights;
using FluentValidation;

namespace Aero.Flight.Application.OpsFlights.ParkPositiions;

public sealed class ParkPositionRequestValidator : AbstractValidator<OpsParkPositionRequest>
{
    public ParkPositionRequestValidator()
    {
        // Code is optional — operators add a placeholder resource first and assign the real code later.
        RuleFor(x => x.Code).MaximumLength(10);
    }
}
