using Microsoft.Extensions.Logging;
using Aero.Scanner.Api.Persistence;
using Aero.Scanner.Contracts.Requests.TextMessages;
using Aero.Shared.Infrastructure.Services;

namespace Aero.Scanner.Api.Services.BaggageMessagesHandlers;

public sealed class BaggageChgMessageServiceHandler(ILogger<BaggageChgMessageServiceHandler> logger, AeroScanDataContext dbContext) : IBaggageMessageHandler<TextMessageBumRequest>
{
    public Task HandleAsync(TextMessageBumRequest request, CancellationToken cancellationToken) => throw new NotImplementedException();
}
