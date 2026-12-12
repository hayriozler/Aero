using Aero.Scanner.Contracts.Requests;
using Aero.Scanner.Domain.Aggregates.Tracking;
using FluentValidation;

namespace Aero.Scanner.Application.Validators;

public sealed class CreateTrackingPointRequestValidator : AbstractValidator<CreateTrackingPointRequest>
{
    public CreateTrackingPointRequestValidator()
    {
        RuleFor(x => x.AirportCode).Matches(TrackingRules.AirportCode).When(x => !string.IsNullOrEmpty(x.AirportCode))
            .WithMessage("Airport code must be 3 letters.");
        RuleFor(x => x.TerminalCode).MaximumLength(10);
        RuleFor(x => x.Code).NotEmpty().MaximumLength(20);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(100);
        RuleFor(x => x.PointType).NameOf<CreateTrackingPointRequest, TrackingPointType>();
        RuleFor(x => x.Stage753).NameOf<CreateTrackingPointRequest, TrackingStage>();
        RuleFor(x => x.Direction).NameOf<CreateTrackingPointRequest, TrackingDirection>();
    }
}

public sealed class UpdateTrackingPointRequestValidator : AbstractValidator<UpdateTrackingPointRequest>
{
    public UpdateTrackingPointRequestValidator()
    {
        RuleFor(x => x.AirportCode).NotEmpty().Matches(TrackingRules.AirportCode).WithMessage("Airport code must be 3 letters.");
        RuleFor(x => x.TerminalCode).MaximumLength(10);
        RuleFor(x => x.Code).NotEmpty().MaximumLength(20);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(100);
        RuleFor(x => x.PointType).NameOf<UpdateTrackingPointRequest, TrackingPointType>();
        RuleFor(x => x.Stage753).NameOf<UpdateTrackingPointRequest, TrackingStage>();
        RuleFor(x => x.Direction).NameOf<UpdateTrackingPointRequest, TrackingDirection>();
    }
}

public sealed class CreateTrackingPointAliasRequestValidator : AbstractValidator<CreateTrackingPointAliasRequest>
{
    public CreateTrackingPointAliasRequestValidator() => RuleFor(x => x.Code).NotEmpty().MaximumLength(100);
}

internal static class TrackingRules
{
    public const string AirportCode = "^[A-Za-z]{3}$";

    // The name of a value, not its number.
    public static IRuleBuilderOptions<T, string> NameOf<T, TEnum>(this IRuleBuilder<T, string> rule) where TEnum : struct, Enum =>
        rule.Must(value => value is not null && Enum.GetNames<TEnum>().Contains(value, StringComparer.OrdinalIgnoreCase))
            .WithMessage($"Must be one of: {string.Join(", ", Enum.GetNames<TEnum>())}.");
}
