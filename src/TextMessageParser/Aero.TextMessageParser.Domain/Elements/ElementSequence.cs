namespace Aero.TextMessageParser.Domain.Elements;

// OrderRank: an element must not appear after an element with a higher rank. Elements with the same rank may
// come in any order. The default (Free) means no ordering rule applies to the element.
public record ElementSequence(string ElementName, ElementRequirement Requirement = ElementRequirement.Optional,
    bool IsMultiple = false, int OrderRank = ElementSequence.Free)
{
    public const int Free = int.MaxValue;
}
