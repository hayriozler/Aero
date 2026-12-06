using Aero.Scanner.Contracts.Requests;
using Aero.Shared.Contracts.Requests;
using FluentValidation;

namespace Aero.Scanner.Application.Validators;

public sealed class ScannerCreateUserRequestValidator : AbstractValidator<ScannerCreateUserRequest>
{
    public ScannerCreateUserRequestValidator()
    {
        RuleFor(x => x.Username).NotEmpty().MaximumLength(50);
        RuleFor(x => x.DisplayName).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Password).NotEmpty().MinimumLength(8);
        RuleFor(x => x.CompanyCode).NotEmpty().MaximumLength(20);
        RuleFor(x => x.RoleNames).NotNull();
    }
}

public sealed class ScannerUpdateUserRequestValidator : AbstractValidator<ScannerUpdateUserRequest>
{
    public ScannerUpdateUserRequestValidator()
    {
        RuleFor(x => x.DisplayName).NotEmpty().MaximumLength(100);
        RuleFor(x => x.RoleNames).NotNull();
        RuleFor(x => x.CompanyCode).MaximumLength(20);
    }
}

public sealed class AdminResetPasswordRequestValidator : AbstractValidator<AdminResetPasswordRequest>
{
    public AdminResetPasswordRequestValidator() => RuleFor(x => x.NewPassword).NotEmpty().MinimumLength(8);
}
