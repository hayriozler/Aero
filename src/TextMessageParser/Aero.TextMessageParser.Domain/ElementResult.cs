using Aero.TextMessageParser.Domain.Elements;

namespace Aero.TextMessageParser.Domain;

public record ElementResult(Element Element, ElementValidationResult? ValidationResult)
{
    /// <summary>The index of the element's line among the element lines of the message: the order the parsed results lose.</summary>
    public int Position { get; init; }
}
