namespace Aero.TextMessageParser.Domain.Elements;

public record ElementSequence(string ElementName, ElementRequirement Requirement = ElementRequirement.Optional,
    bool IsMultiple = false);
