using Aero.Flight.Contracts.Requests.Metadatas;
using FluentValidation;

namespace Aero.Flight.Application.Metadatas.Validators;

public sealed class CheckinClassRequestValidator : AbstractValidator<CheckinClassRequest>
{
    public CheckinClassRequestValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(10);
        RuleFor(x => x.Description).NotEmpty().MaximumLength(50);
    }
}
