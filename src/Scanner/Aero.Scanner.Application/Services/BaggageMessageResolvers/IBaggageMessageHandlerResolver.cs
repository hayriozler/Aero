using Aero.Scanner.Application.Services.BaggageMessagesHandlers;

namespace Aero.Scanner.Application.Services.BaggageMessageResolvers;

public interface IBaggageMessageHandlerResolver<T>
{
    IBaggageMessageHandler<T> Resolve();
}
