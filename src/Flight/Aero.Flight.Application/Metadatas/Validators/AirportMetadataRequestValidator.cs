using Aero.Flight.Contracts.Requests.Metadatas;
using Aero.Shared.Application.Tenancy;
using FluentValidation;

namespace Aero.Flight.Application.Metadatas.Validators;

public sealed class AirportMetadataRequestValidator : AbstractValidator<AirportRequest>
{
    public AirportMetadataRequestValidator(ITimezoneCatalog timezones)
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(10);
        RuleFor(x => x.IataCode).MaximumLength(3);
        RuleFor(x => x.IcaoCode).MaximumLength(4);
        RuleFor(x => x.Name).MaximumLength(50);
        RuleFor(x => x.DisplayName).MaximumLength(100);
        RuleFor(x => x.CountryCode).MaximumLength(3);
        // The time zones are in the tenant catalog, out of reach of a foreign key.
        RuleFor(x => x.TimezoneCode).MaximumLength(50)
            .MustAsync(async (code, ct) => await timezones.ExistsAsync(code ?? string.Empty, ct))
            .When(x => !string.IsNullOrWhiteSpace(x.TimezoneCode))
            .WithMessage(x => $"'{x.TimezoneCode}' is not a known time zone.");
    }
}
