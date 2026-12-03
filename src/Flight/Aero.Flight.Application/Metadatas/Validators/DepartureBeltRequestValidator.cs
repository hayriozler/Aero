using Aero.Flight.Contracts.Requests.Metadatas;
using FluentValidation;

namespace Aero.Flight.Application.Metadatas.Validators;

public sealed class DepartureBeltRequestValidator : AbstractValidator<DepartureBeltRequest>
{
    public DepartureBeltRequestValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(10);
        RuleFor(x => x.Description).MaximumLength(200);
    }
}
