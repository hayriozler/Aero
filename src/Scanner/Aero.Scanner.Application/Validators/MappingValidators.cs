using Aero.Scanner.Contracts.Consts;
using Aero.Scanner.Contracts.Requests;
using FluentValidation;

namespace Aero.Scanner.Application.Validators;

public sealed class CreateAirlineClassMapRequestValidator : AbstractValidator<CreateAirlineClassMapRequest>
{
    public CreateAirlineClassMapRequestValidator()
    {
        RuleFor(x => x.AirlineCode).NotEmpty().MaximumLength(6);
        RuleFor(x => x.SourceClass).NotNull()
            .WithMessage("Source class must be a single character (max 1).");
        RuleFor(x => x.TargetClass).NotNull()
            .WithMessage("Target class must be a single character (max 1).");
    }
}

public sealed class UpdateAirlineClassMapRequestValidator : AbstractValidator<UpdateAirlineClassMapRequest>
{
    public UpdateAirlineClassMapRequestValidator() => RuleFor(x => x.TargetClass).NotNull()
            .WithMessage("Target class must be a single character (max 1).");
}

public sealed class CreateResourceStatusMapRequestValidator : AbstractValidator<CreateResourceStatusMapRequest>
{
    public CreateResourceStatusMapRequestValidator()
    {
        RuleFor(x => x.SourceResourceName).NotEmpty().MaximumLength(20);
        RuleFor(x => x.SourceResourceStatus).NotEmpty().MaximumLength(20);
        RuleFor(x => x.TargetResourceStatus).Must(ResourceStatusCodes.IsValid)
            .WithMessage("Target status must be OPEN, CLOSED, UNKNOWN or IGNORE.");
    }
}

public sealed class UpdateResourceStatusMapRequestValidator : AbstractValidator<UpdateResourceStatusMapRequest>
{
    public UpdateResourceStatusMapRequestValidator() => RuleFor(x => x.TargetResourceStatus).Must(ResourceStatusCodes.IsValid)
            .WithMessage("Target status must be OPEN, CLOSED, UNKNOWN or IGNORE.");
}

public sealed class CreateFlightStatusMapRequestValidator : AbstractValidator<CreateFlightStatusMapRequest>
{
    public CreateFlightStatusMapRequestValidator()
    {
        RuleFor(x => x.Direction).Must(d => d is "Arrival" or "Departure").WithMessage("Direction must be Arrival or Departure.");
        RuleFor(x => x.SourceStatus).NotEmpty().MaximumLength(20);
        RuleFor(x => x.TargetStatus).Must((request, target) => FlightStatusNames.IsValid(request.Direction, target))
            .WithMessage("Choose one of the Scanner statuses for this direction.");
    }
}

public sealed class UpdateFlightStatusMapRequestValidator : AbstractValidator<UpdateFlightStatusMapRequest>
{
    public UpdateFlightStatusMapRequestValidator() => RuleFor(x => x.TargetStatus).NotEmpty().MaximumLength(20);
}
