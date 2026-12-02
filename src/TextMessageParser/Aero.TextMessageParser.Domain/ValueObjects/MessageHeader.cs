namespace Aero.TextMessageParser.Domain.ValueObjects;

public sealed record MessageHeader(string Identifier, string? SecondaryIdentifier, string? ChangeOfStatus)
{
    public string RoutingKey => Identifier + SecondaryIdentifier + ChangeOfStatus;
}
