using Aero.Scanner.Contracts.Consts;
using Aero.Scanner.Contracts.Requests;
using Aero.Scanner.Domain.Aggregates.Mappings;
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

public sealed class CreateArrivalDayOffsetRequestValidator : AbstractValidator<CreateArrivalDayOffsetRequest>
{
    public CreateArrivalDayOffsetRequestValidator()
    {
        RuleFor(x => x.AirlineCode).NotEmpty().Matches("^[A-Za-z0-9]{2,3}$")
            .WithMessage("Airline code must be 2 or 3 letters or digits.");
        // As messages carry it: the number without the airline code, with an optional letter after it.
        RuleFor(x => x.FlightNumber).NotEmpty().Matches("^[0-9]{1,5}[A-Za-z]?$")
            .WithMessage("Flight number is the number without the airline code, for example 1234.");
        RuleFor(x => x.DaysAfterDeparture).InclusiveBetween(ArrivalDayOffset.MinDays, ArrivalDayOffset.MaxDays);
    }
}

public sealed class UpdateArrivalDayOffsetRequestValidator : AbstractValidator<UpdateArrivalDayOffsetRequest>
{
    public UpdateArrivalDayOffsetRequestValidator() =>
        RuleFor(x => x.DaysAfterDeparture).InclusiveBetween(ArrivalDayOffset.MinDays, ArrivalDayOffset.MaxDays);
}
