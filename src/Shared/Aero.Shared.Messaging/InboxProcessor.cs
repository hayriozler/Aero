using System.Text.Json;
using Aero.Shared.Contracts.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Aero.Shared.Messaging;

/// <summary>What one <see cref="InboxProcessor.ProcessNextAsync"/> call did.</summary>
public enum InboxStep
{
    /// <summary>No message is due.</summary>
    Idle,
    /// <summary>Another processor is working on this database.</summary>
    Busy,
    Processed,
    Skipped,
    Waiting,
    Expired,
    /// <summary>The attempt failed; the message is tried again later.</summary>
    Failed,
    Dead
}

public sealed record InboxRunResult(int Processed, int Skipped, int Waiting, int Expired, int Failed, int Dead)
{
    public int Total => Processed + Skipped + Waiting + Expired + Failed + Dead;
}

/// <summary>
/// Handles the inbox of one tenant database, one message per transaction, oldest first. The lock, the choice of the message,
/// the handler's changes and the new state commit together, so a message takes effect once.
/// </summary>
/// <remarks>
/// The caller gives a factory of service scopes with the tenant already resolved. Every attempt gets a scope of its own, so
/// nothing a failed one tracked is left behind. An exception of the database outside the handling of a message is thrown to
/// the caller, which decides when to try again.
/// </remarks>
public sealed class InboxProcessor(IOptions<InboxOptions> options, TimeProvider clock, ILogger<InboxProcessor> logger)
{
    private readonly InboxOptions _options = options.Value;

    /// <summary>Handles messages until none is due, another processor holds the lock or the run limit is reached.</summary>
    public async Task<InboxRunResult> ProcessAsync(Func<CancellationToken, ValueTask<AsyncServiceScope>> createScope, CancellationToken ct)
    {
        int processed = 0, skipped = 0, waiting = 0, expired = 0, failed = 0, dead = 0;
        for (var handled = 0; handled < _options.MaxMessagesPerRun; handled++)
        {
            switch (await ProcessNextAsync(createScope, ct))
            {
                case InboxStep.Processed: processed++; break;
                case InboxStep.Skipped: skipped++; break;
                case InboxStep.Waiting: waiting++; break;
                case InboxStep.Expired: expired++; break;
                case InboxStep.Failed: failed++; break;
                case InboxStep.Dead: dead++; break;
                default: return Result();
            }
        }
        return Result();

        InboxRunResult Result() => new(processed, skipped, waiting, expired, failed, dead);
    }

    public async Task<InboxStep> ProcessNextAsync(Func<CancellationToken, ValueTask<AsyncServiceScope>> createScope, CancellationToken ct)
    {
        InboxMessage? picked = null;
        try
        {
            return await InTransactionAsync(createScope, async (services, store) =>
            {
                picked = null;
                if (!await store.LockAsync(wait: false, ct))
                    return InboxStep.Busy;
                picked = await store.NextEligibleAsync(clock.GetUtcNow(), ct);
                if (picked is null)
                    return InboxStep.Idle;

                // The handler gets a copy: after a failure, picked must still be the state that was read.
                var row = await store.FindAsync(picked.Id, ct) ?? throw new InvalidOperationException($"Inbox message {picked.Id} is gone.");
                var step = await HandleAsync(services, row, ct);
                await store.SaveStateAsync(row, ct);
                return step;
            }, ct);
        }
        catch (Exception ex) when (picked is not null && !ct.IsCancellationRequested)
        {
            return await RecordFailureAsync(createScope, picked, ex, ct);
        }
    }

    private async Task<InboxStep> HandleAsync(IServiceProvider services, InboxMessage row, CancellationToken ct)
    {
        MessageEnvelope? envelope;
        try
        {
            envelope = JsonSerializer.Deserialize<MessageEnvelope>(row.Payload, JsonSerializerOptions.Web);
        }
        catch (JsonException)
        {
            return Unreadable(row, "The payload is not a message envelope.");
        }
        if (envelope is null)
            return Unreadable(row, "The payload is not a message envelope.");

        var handler = services.GetServices<IInboxHandler>().SingleOrDefault(h => h.CanHandle(row.Type, row.Version));
        if (handler is null)
            return Unreadable(row, $"No handler for message type {row.Type} version {row.Version}.");

        var result = await handler.HandleAsync(envelope, ct);
        var now = clock.GetUtcNow();
        switch (result)
        {
            case InboxResult.DoneResult:
                row.MarkProcessed(now);
                return InboxStep.Processed;
            case InboxResult.SkippedResult:
                row.MarkSkipped(now);
                return InboxStep.Skipped;
            case InboxResult.WaitResult wait when wait.ExpiresAtUtc <= now:
                row.MarkExpired(now);
                logger.LogWarning("Inbox message {Id} ({Type}) expired while waiting for {Key}.", row.Id, row.Type, wait.Key);
                return InboxStep.Expired;
            case InboxResult.WaitResult wait:
                row.MarkWaiting(wait.Key, wait.BlocksOrderingKey, now + _options.WaitRetryDelay);
                return InboxStep.Waiting;
            default:
                throw new InvalidOperationException($"Handler {handler.GetType().Name} returned no result.");
        }
    }

    private InboxStep Unreadable(InboxMessage row, string error)
    {
        row.MarkDead(error, clock.GetUtcNow());
        logger.LogError("Inbox message {Id} is dead: {Error}", row.Id, row.LastError);
        return InboxStep.Dead;
    }

    private async Task<InboxStep> RecordFailureAsync(Func<CancellationToken, ValueTask<AsyncServiceScope>> createScope,
        InboxMessage picked, Exception failure, CancellationToken ct)
    {
        var error = InboxErrors.Describe(failure);
        var step = await InTransactionAsync(createScope, async (_, store) =>
        {
            await store.LockAsync(wait: true, ct);
            var row = await store.FindAsync(picked.Id, ct);

            // The rollback released the lock, so another processor may have handled the message in between.
            if (row is null || row.Attempts != picked.Attempts || row.Status is not (InboxStatus.Pending or InboxStatus.Waiting))
                return InboxStep.Failed;

            var now = clock.GetUtcNow();
            row.MarkFailed(error, now, now + RetryDelay(row.Attempts), _options.MaxAttempts);
            await store.SaveStateAsync(row, ct);
            return row.Status == InboxStatus.Dead ? InboxStep.Dead : InboxStep.Failed;
        }, ct);

        // Not the exception itself: its message can quote the payload.
        logger.LogError("Handling inbox message {Id} ({Type}) failed, attempt {Attempt}, result {Step}: {Error}. {Stack}",
            picked.Id, picked.Type, picked.Attempts + 1, step, error, InboxErrors.StackOf(failure));
        return step;
    }

    private TimeSpan RetryDelay(int failuresSoFar)
    {
        var ticks = _options.RetryDelay.Ticks * Math.Pow(2, failuresSoFar);
        return ticks < _options.MaxRetryDelay.Ticks ? TimeSpan.FromTicks((long)ticks) : _options.MaxRetryDelay;
    }

    // The execution strategy retries the whole transaction after a transient error, each time with a fresh scope.
    private static async Task<T> InTransactionAsync<T>(Func<CancellationToken, ValueTask<AsyncServiceScope>> createScope,
        Func<IServiceProvider, IInboxStore, Task<T>> work, CancellationToken ct)
    {
        await using var strategyScope = await createScope(ct);
        var strategy = strategyScope.ServiceProvider.GetRequiredService<IInboxStore>().CreateExecutionStrategy();

        return await strategy.ExecuteAsync(async () =>
        {
            await using var scope = await createScope(ct);
            var store = scope.ServiceProvider.GetRequiredService<IInboxStore>();
            await using var transaction = await store.BeginTransactionAsync(ct);
            var result = await work(scope.ServiceProvider, store);
            await transaction.CommitAsync(ct);
            return result;
        });
    }
}
