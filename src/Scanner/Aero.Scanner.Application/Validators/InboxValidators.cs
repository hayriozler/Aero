using Aero.Scanner.Contracts.Requests;
using FluentValidation;

namespace Aero.Scanner.Application.Validators;

public sealed class RequeueInboxMessagesRequestValidator : AbstractValidator<RequeueInboxMessagesRequest>
{
    public const int MaxIds = 500;

    public RequeueInboxMessagesRequestValidator() => RuleFor(x => x.Ids).NotEmpty()
        .Must(ids => ids is null || ids.Count <= MaxIds).WithMessage($"At most {MaxIds} messages at once.");
}
