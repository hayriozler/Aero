using Aero.Fids.Application.Datasets;
using Aero.Flight.Contracts.Datasets;
using Aero.Flight.Contracts.Topology;
using Aero.Shared.Messaging.Infrastructure.RabbitMq;
using RabbitMQ.Client;

namespace Aero.Fids.Web.Datasets;

/// <summary>
/// Reads the replies to the dataset requests of FIDS from aerofids.dataset-replies. It only hands the bytes to the request that waits for them;
/// the caller inflates and reads them. A reply nobody waits for (late, or from before a restart) is acknowledged and ignored.
/// </summary>
internal sealed class DatasetReplyConsumer(IConnection connection, IDatasetReplySink sink, ILogger<DatasetReplyConsumer> logger)
    : RabbitMqConsumer(new QueueBinding(QueueNames.AeroFidsDatasetReplies, ExchangeNames.DatasetReplies, RoutingKeys.Datasets.ReplyPatternFor(DatasetServices.Fids)), logger)
{
    private static readonly string _prefix = DatasetServices.Fids + ".";

    protected override Task<IConnection?> ConnectAsync(CancellationToken ct) => Task.FromResult<IConnection?>(connection);

    protected override Task<bool> HandleAsync(ConsumedMessage message, CancellationToken ct) => Task.FromResult(Route(message));

    internal bool Route(ConsumedMessage message)
    {
        // The routing key is "fids.{requestId}".
        var key = message.RoutingKey;
        var requestId = key.StartsWith(_prefix, StringComparison.Ordinal) ? key[_prefix.Length..] : key;
        if (!sink.Complete(message.TenantId, requestId, message.Body))
            logger.LogInformation("Ignored a dataset reply {RequestId} that no request waits for.", requestId);
        return true;
    }
}
