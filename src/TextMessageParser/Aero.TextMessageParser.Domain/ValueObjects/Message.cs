namespace Aero.TextMessageParser.Domain.ValueObjects;

public sealed record Message(
    MessageHeader Header,
    IReadOnlyList<ElementDetail> Elements,
    MessageFooter Footer);
