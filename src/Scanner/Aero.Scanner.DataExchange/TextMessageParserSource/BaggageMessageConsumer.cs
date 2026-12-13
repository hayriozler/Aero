using System.Data.Common;
using Aero.Shared.Contracts.Messaging;
using Aero.Shared.Messaging;
using Aero.Shared.Messaging.Infrastructure.RabbitMq;
using RabbitMQ.Client;

namespace Aero.Scanner.DataExchange.TextMessageParserSource;

/// <summary>
/// Receives the parser events of one tenant into its BRS inbox, where <see cref="ParsedEventInboxHandler"/> applies them. A
/// message is acknowledged once it is stored. One at a time and, with several instances, by one of them, so the inbox gets the
/// events in the order the parser published them. While the BRS database cannot be written the message stays in the queue,
/// however long that takes; only a message that can never be stored goes to the dead-letter queue.
/// </summary>
internal sealed class BaggageMessageConsumer(
    string tenantId, Func<IConnection?> connection, TextMessageParserTenantScopes scopes, ILogger logger,
    RabbitMqConsumerOptions? options = null)
    : RabbitMqConsumer(BindingOf(tenantId), logger, options ?? Options())
{
    public static QueueBinding BindingOf(string tenantId) =>
        new(BaggageTopology.Queue(tenantId), BaggageTopology.Exchange, BaggageTopology.BindingKey(tenantId))
        {
            Arguments = new Dictionary<string, object?> { ["x-single-active-consumer"] = true }
        };

    public static RabbitMqConsumerOptions Options() => new() { Prefetch = 1, GivenUpBeforeDown = int.MaxValue };

    protected override Task<IConnection?> ConnectAsync(CancellationToken ct) => Task.FromResult(connection());

    protected override async Task<bool> HandleAsync(ConsumedMessage message, CancellationToken ct)
    {
        // The queue is of this tenant; anything else in it was put there by mistake and is kept in the dead-letter queue.
        if (!string.Equals(message.TenantId, tenantId, StringComparison.OrdinalIgnoreCase)
            || ParserEnvelopes.FromBroker(tenantId, message.Body.Span) is not { } envelope)
            return false;

        // A tenant switched off a moment ago: the message waits until the consumer is stopped, and then in the queue.
        await using var scope = await scopes.CreateAsync(tenantId, ct)
            ?? throw new InvalidOperationException($"Tenant {tenantId} does not receive parser messages any more.");
        await scope.ServiceProvider.GetRequiredService<IInboxStore>().AcceptAsync(ParserEnvelopes.Source, envelope, ct);
        return true;
    }

    // Only what is wrong with the message itself: a value the database or the inbox refuses (SQLSTATE classes 22, data, and 23,
    // constraint). Anything else can pass: a database that is down, not migrated yet or wrongly configured.
    protected override bool KeepTrying(Exception failure)
    {
        for (var e = failure; e is not null; e = e.InnerException)
        {
            if (e is ArgumentException || e is DbException { SqlState: ['2', '2' or '3', ..] })
                return false;
        }
        return true;
    }
}
