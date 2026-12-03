using Aero.Shared.Application.Tenancy;
using Aero.Shared.Contracts.Tenancy;
using Aero.Shared.Domain;
using Aero.TextMessageParser.Application.Persistence;
using Aero.TextMessageParser.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Aero.TextMessageParser.Application.Services;

public class MessageProcessingService(
    ILogger<MessageProcessingService> logger,
    IServiceScopeFactory serviceFactory,
    ITenantStore tenantStore,
    IOptions<MessageProcessingOptions> optionsAccessor) : BackgroundService
{
    private readonly MessageProcessingOptions _options = optionsAccessor.Value;
    private readonly Dictionary<string, DateTime> _nextRecoveryAt = new(StringComparer.OrdinalIgnoreCase);
    private string? _tenantSummary;

    private AsyncServiceScope CreateTenantScope(TenantInfo tenant)
    {
        var scope = serviceFactory.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().Set(tenant);
        return scope;
    }

    private static bool HasParserDatabase(TenantInfo tenant) =>
        tenant.TenantInterfaces.Any(i => i.Settings.Any(s =>
            string.Equals(s.Key, TenantInterfaceSettingConst.TextParserConnectionStringKey, StringComparison.OrdinalIgnoreCase)));

    private async Task RecoverStaleRecordsAsync(TenantInfo tenant, CancellationToken cancellationToken)
    {
        await using var scope = CreateTenantScope(tenant);
        var dbContext = scope.ServiceProvider.GetRequiredService<ITextMessageParserDbContext>();
        var cutoff = DateTime.UtcNow - _options.StaleThreshold;
        var maxAttempts = _options.MaxAttempts;

        var exhausted = await dbContext.TextMessages
            .Where(m => m.Status == TextMessageStatus.Processing
                     && m.ProcessingStartedAt < cutoff
                     && m.AttemptCount >= maxAttempts)
            .ExecuteUpdateAsync(s => s
                .SetProperty(m => m.Status, TextMessageStatus.Error)
                .SetProperty(m => m.ProcessedAtUtc, (DateTime?)DateTime.UtcNow),
                cancellationToken);

        var recovered = await dbContext.TextMessages
            .Where(m => m.Status == TextMessageStatus.Processing
                     && m.ProcessingStartedAt < cutoff)
            .ExecuteUpdateAsync(s => s
                .SetProperty(m => m.Status, TextMessageStatus.NotProcessed)
                .SetProperty(m => m.ProcessingStartedAt, (DateTime?)null),
                cancellationToken);

        if (exhausted > 0)
            logger.LogWarning("Tenant {TenantId}: marked {Count} stale PROCESSING records as ERROR after {MaxAttempts} attempts", tenant.Id, exhausted, maxAttempts);
        if (recovered > 0)
            logger.LogWarning("Tenant {TenantId}: recovered {Count} stale PROCESSING records", tenant.Id, recovered);
    }

    private async Task<int> ProcessBatchAsync(TenantInfo tenant, CancellationToken cancellationToken)
    {
        List<long> claimedIds;
        await using (var scope = CreateTenantScope(tenant))
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<ITextMessageParserDbContext>();
            claimedIds = await dbContext.ClaimPendingAsync(DateTime.UtcNow, _options.BatchSize, cancellationToken);
        }

        if (claimedIds.Count == 0)
        {
            logger.LogDebug("Tenant {TenantId}: no messages found for processing", tenant.Id);
            return 0;
        }

        logger.LogInformation("Tenant {TenantId}: processing batch of {Count} messages", tenant.Id, claimedIds.Count);

        await Parallel.ForEachAsync(
            claimedIds,
            new ParallelOptions { MaxDegreeOfParallelism = _options.MaxParallelism, CancellationToken = cancellationToken },
            (messageId, ct) => ProcessOneAsync(tenant, messageId, ct));

        return claimedIds.Count;
    }

    private async ValueTask ProcessOneAsync(TenantInfo tenant, long messageId, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = CreateTenantScope(tenant);
            var dbContext = scope.ServiceProvider.GetRequiredService<ITextMessageParserDbContext>();
            var message = await dbContext.TextMessages.FirstAsync(m => m.Id == messageId, cancellationToken);

            var isSuccess = await ProcessMessageAsync(message, scope.ServiceProvider, dbContext, cancellationToken);
            if (isSuccess)
            {
                message.MarkProcessed(DateTime.UtcNow);
                logger.LogInformation("Tenant {TenantId}: message {Id} processed successfully", tenant.Id, message.Id);
            }
            else
            {
                message.MarkFailed(DateTime.UtcNow);
                logger.LogInformation("Tenant {TenantId}: message {Id} processed with errors", tenant.Id, message.Id);
            }
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Failed to process message {Id} of tenant {TenantId}", messageId, tenant.Id);
            await RecordFailureAsync(tenant, messageId, ex, cancellationToken);
        }
    }

    private async Task RecordFailureAsync(TenantInfo tenant, long messageId, Exception exception, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = CreateTenantScope(tenant);
            var dbContext = scope.ServiceProvider.GetRequiredService<ITextMessageParserDbContext>();
            var message = await dbContext.TextMessages.FirstAsync(m => m.Id == messageId, cancellationToken);

            var retry = FailureClassifier.IsTransient(exception) && message.TryRelease(_options.MaxAttempts);
            if (!retry)
                message.MarkFailed(DateTime.UtcNow);
            else
                logger.LogWarning("Tenant {TenantId}: message {Id} will be retried, attempt {Attempt} of {MaxAttempts}", tenant.Id, messageId, message.AttemptCount, _options.MaxAttempts);

            var description = $"{exception.GetType().Name}: {exception.Message}";
            if (description.Length > 250) description = description[..250];
            dbContext.MessageErrors.Add(TextMessageError.Create(
                messageId, ErrorCodes.UNHANDLED_PROCESSING_ERROR, description));
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (Exception recordingFailure) when (recordingFailure is not OperationCanceledException)
        {
            logger.LogError(recordingFailure, "Could not record the failure of message {Id} of tenant {TenantId}", messageId, tenant.Id);
        }
    }

    private async Task<bool> ProcessMessageAsync(
        TextMessage message,
        IServiceProvider scopedServices,
        ITextMessageParserDbContext textParserDataContext,
        CancellationToken cancellationToken)
    {
        var key = message.Header.RoutingKey;

        var processor = scopedServices.GetKeyedService<IMessageProcessor>(key);
        if (processor is null)
        {
            textParserDataContext.MessageErrors.Add(TextMessageError.Create(
                message.Id,
                ErrorCodes.NO_MSG_REGISTERED_HANDLER,
                $"No handler registered for message type {key}"));
            logger.LogError("No handler registered for message type '{Key}'", key);
            return false;
        }

        return await processor.ProcessAsync(message, cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("MessageProcessingService started");

        while (!stoppingToken.IsCancellationRequested)
        {
            var moreWork = false;
            try
            {
                var tenants = await tenantStore.GetActiveTenantsAsync(stoppingToken);
                var parserTenants = tenants.Where(HasParserDatabase).ToList();
                LogTenantsWhenChanged(parserTenants, tenants);
                foreach (var tenant in parserTenants)
                    moreWork |= await ProcessTenantAsync(tenant, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Could not read the active tenants");
            }

            if (moreWork)
                continue;

            await Task.Delay(_options.PollInterval, stoppingToken);
        }

        logger.LogInformation("MessageProcessingService stopped");
    }

    // Returns true when a tenant claimed a full batch, so the loop runs again without waiting.
    private async Task<bool> ProcessTenantAsync(TenantInfo tenant, CancellationToken stoppingToken)
    {
        using var tenantScope = logger.BeginScope(new Dictionary<string, object> { ["TenantId"] = tenant.Id });
        try
        {
            logger.LogDebug("Polling tenant {TenantId}", tenant.Id);
            var now = DateTime.UtcNow;
            if (!_nextRecoveryAt.TryGetValue(tenant.Id, out var nextRecoveryAt) || now >= nextRecoveryAt)
            {
                await RecoverStaleRecordsAsync(tenant, stoppingToken);
                _nextRecoveryAt[tenant.Id] = now + _options.RecoveryInterval;
            }

            return await ProcessBatchAsync(tenant, stoppingToken) >= _options.BatchSize;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Unhandled error in the message processing batch of tenant {TenantId}", tenant.Id);
            return false;
        }
    }

    private void LogTenantsWhenChanged(IReadOnlyList<TenantInfo> parserTenants, IReadOnlyList<TenantInfo> activeTenants)
    {
        var processed = string.Join(", ", parserTenants.Select(t => t.Id).Order(StringComparer.OrdinalIgnoreCase));
        var skipped = string.Join(", ", activeTenants.Except(parserTenants).Select(t => t.Id).Order(StringComparer.OrdinalIgnoreCase));
        var summary = processed + "|" + skipped;
        if (summary == _tenantSummary)
            return;

        _tenantSummary = summary;
        if (parserTenants.Count == 0)
            logger.LogWarning("No active tenant has a text parser database; nothing to process. Skipped: {SkippedTenants}", skipped);
        else
            logger.LogInformation("Processing messages for tenants: {Tenants}. Skipped, no text parser database: {SkippedTenants}", processed, skipped);
    }
}
