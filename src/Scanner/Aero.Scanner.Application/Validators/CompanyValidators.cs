using Aero.Scanner.Contracts.Requests;
using Aero.Scanner.Domain.Enums;
using FluentValidation;

namespace Aero.Scanner.Application.Validators;

public sealed class CreateCompanyRequestValidator : AbstractValidator<CreateCompanyRequest>
{
    public CreateCompanyRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(150);
        RuleFor(x => x.Code).NotEmpty().MaximumLength(20);
        RuleFor(x => x.Email).EmailAddress().MaximumLength(150).When(x => !string.IsNullOrWhiteSpace(x.Email));
        RuleFor(x => x.Phone).MaximumLength(30);
        RuleFor(x => x.Address).MaximumLength(300);
        RuleFor(x => x.Type)
            .NotEmpty()
            .Must(t => Enum.TryParse<CompanyType>(t, ignoreCase: true, out _))
            .WithMessage("Invalid company type. Expected: AirportOperator | HandlingAgent");
    }
}

public sealed class UpdateCompanyRequestValidator : AbstractValidator<UpdateCompanyRequest>
{
    public UpdateCompanyRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(150);
        RuleFor(x => x.Code).NotEmpty().MaximumLength(20);
        RuleFor(x => x.Email).EmailAddress().MaximumLength(150).When(x => !string.IsNullOrWhiteSpace(x.Email));
        RuleFor(x => x.Phone).MaximumLength(30);
        RuleFor(x => x.Address).MaximumLength(300);
        RuleFor(x => x.Type)
            .NotEmpty()
            .Must(t => Enum.TryParse<CompanyType>(t, ignoreCase: true, out _))
            .WithMessage("Invalid company type. Expected: AirportOperator | HandlingAgent");
    }
}
