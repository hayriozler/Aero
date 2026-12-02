using Aero.Flight.Contracts.Requests.Metadatas;
using FluentValidation;

namespace Aero.Flight.Application.Metadatas.Validators;

public sealed class AirlineLogoRenameRequestValidator : AbstractValidator<AirlineLogoRenameRequest>
{
    public AirlineLogoRenameRequestValidator() => RuleFor(x => x.Name).NotEmpty().MaximumLength(50);
}
