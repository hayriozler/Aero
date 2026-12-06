using Aero.Scanner.Contracts.Requests;
using FluentValidation;

namespace Aero.Scanner.Application.Validators;

public sealed class SystemConfigurationRequestValidator : AbstractValidator<CreateSystemConfigurationRequest>
{
    public SystemConfigurationRequestValidator()
    {
        RuleFor(x => x.Key)
            .NotEmpty();
        RuleFor(x => x.Value).NotEmpty();
    }
}
