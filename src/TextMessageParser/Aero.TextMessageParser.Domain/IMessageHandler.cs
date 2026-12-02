namespace Aero.TextMessageParser.Domain;

public interface IMessageHandler
{
    string MessageName { get; }
    string EndIdentifier { get; }
    string RoutingKey { get; }
}
