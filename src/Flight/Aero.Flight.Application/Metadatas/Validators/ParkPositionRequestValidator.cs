using Aero.Flight.Contracts.Requests.Metadatas;
using FluentValidation;

namespace Aero.Flight.Application.Metadatas.Validators;

public sealed class ParkPositionRequestValidator : AbstractValidator<ParkPositionRequest>
{
    public ParkPositionRequestValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(10);
        RuleFor(x => x.TypeCode).MaximumLength(10);
        RuleFor(x => x.Description).MaximumLength(200);
    }
}
