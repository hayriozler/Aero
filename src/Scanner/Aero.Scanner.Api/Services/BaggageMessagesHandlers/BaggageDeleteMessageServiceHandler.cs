using Microsoft.Extensions.Logging;
using Aero.Scanner.Contracts.Requests.TextMessages;
using Aero.Shared.Infrastructure.Services;
using Aero.Shared.Application.Services;

namespace Aero.Scanner.Api.Services.BaggageMessagesHandlers;

public sealed class BaggageDeleteMessageServiceHandler(ILogger<BaggageDeleteMessageServiceHandler> logger)
    : IBaggageMessageHandler<TextMessageDepartureBagDeleteRequest>
{
    public Task HandleAsync(TextMessageDepartureBagDeleteRequest request, CancellationToken cancellationToken) => throw new NotImplementedException();
}