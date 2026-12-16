using Aero.Flight.Application.Messaging;
using Aero.Flight.Contracts.Topology;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Aero.Flight.Infrastructure.Messaging;

internal sealed class DebugMessageSinkService(IMessageBus messageBus, ILogger<DebugMessageSinkService> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await messageBus.DeclareSinkAsync("debug.metadata-events", ExchangeNames.MetadataEvents, "#", maxQueueLength: 1000, stoppingToken);
        await messageBus.DeclareSinkAsync("debug.events", ExchangeNames.Events, "#", maxQueueLength: 1000, stoppingToken);

        logger.LogInformation("Debug sink queues bound: debug.metadata-events, debug.events.");
    }
}
