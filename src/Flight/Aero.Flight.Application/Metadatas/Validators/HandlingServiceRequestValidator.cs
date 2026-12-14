using Aero.Flight.Application.Interfaces;
using Aero.Flight.Contracts.Metadatas;
using Aero.Flight.Contracts.Requests.Metadatas;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Aero.Flight.Application.Metadatas.Validators;

public sealed class HandlingServiceRequestValidator : AbstractValidator<HandlingServiceRequest>
{
    public HandlingServiceRequestValidator(IFlightDbContext db)
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(10);
        // A unit saved before the list existed stays valid for the service that already has it.
        RuleFor(x => x.Unit)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .MaximumLength(15)
            .MustAsync(async (request, unit, ct) =>
                HandlingUnits.IsKnown(unit)
                || await db.HandlingServiceSet.AnyAsync(s => s.Id == request.Code && s.Unit == unit, ct))
            .WithMessage("'{PropertyValue}' is not a known unit.");
        RuleFor(x => x.Description).MaximumLength(200);
    }
}
