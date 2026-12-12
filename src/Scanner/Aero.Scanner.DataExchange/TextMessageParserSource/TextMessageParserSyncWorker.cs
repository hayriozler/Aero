using Aero.Scanner.Application.TextMessages;
using Aero.Scanner.Infrastructure.TextMessageParser;
using Aero.Shared.Messaging;
using Microsoft.Extensions.Options;

namespace Aero.Scanner.DataExchange.TextMessageParserSource;

/// <summary>
/// Pulls the baggage and flight events of every tenant that has the text parser and scanner interfaces from the Text Message Parser
/// into the BRS inbox of the tenant, or with UseInbox = false applies them directly (see <see cref="ParserFeedPump"/>). Polls on a timer, tenants are looked at again each round,
/// and a parser that is down makes the poll wait longer (doubling up to the configured maximum) instead of failing the service.
/// </summary>
internal sealed class TextMessageParserSyncWorker(
    TextMessageParserTenantScopes scopes, ParserFeedPump pump, IOptions<TextMessageParserSourceOptions> sourceOptions,
    IOptions<TextMessageParserClientOptions> clientOptions, ILogger<TextMessageParserSyncWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var options = sourceOptions.Value;
        if (!options.Enabled)
        {
            logger.LogInformation("Pulling from the Text Message Parser is switched off (TextMessageParserSource:Enabled).");
            return;
        }
        if (!clientOptions.Value.IsConfigured)
        {
            logger.LogWarning("TextMessageParser:ClientSecret is not set, so the Scanner does not pull baggage and flight events from the Text Message Parser.");
            return;
        }

        var poll = TimeSpan.FromSeconds(Math.Max(1, options.PollSeconds));
        var maxWait = TimeSpan.FromSeconds(Math.Max(options.PollSeconds, options.MaxBackoffSeconds));
        var failures = 0;

        // Let the host finish starting (and the migrations' data be there) before the first round.
        await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            failures = await PollAllTenantsAsync(stoppingToken) ? 0 : failures + 1;
            var wait = failures == 0 ? poll : TimeSpan.FromTicks(Math.Min(maxWait.Ticks, poll.Ticks << Math.Min(failures, 10)));
            await Task.Delay(wait, stoppingToken);
        }
    }

    // True when every tenant was polled without a failure of the parser or the tenant catalog.
    private async Task<bool> PollAllTenantsAsync(CancellationToken ct)
    {
        IReadOnlyList<string> tenants;
        try
        {
            tenants = await scopes.EnabledTenantIdsAsync(ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogError(ex, "Reading the tenants for the Text Message Parser poll failed.");
            return false;
        }

        var allWell = true;
        foreach (var tenantId in tenants)
            allWell &= await PollTenantAsync(tenantId, ct);
        return allWell;
    }

    private async Task<bool> PollTenantAsync(string tenantId, CancellationToken ct)
    {
        try
        {
            await using var clientScope = await scopes.CreateAsync(tenantId, ct);
            if (clientScope is not { } scope)
                return true;

            var client = scope.ServiceProvider.GetRequiredService<ITextMessageParserClient>();
            if (sourceOptions.Value.UseInbox)
                return await PollIntoInboxAsync(tenantId, client, ct);

            var result = await pump.PumpAsync(tenantId, client, async apply =>
            {
                // A scope per event: a failed save leaves nothing behind for the next one.
                await using var eventScope = await scopes.CreateAsync(tenantId, ct) ?? throw new InvalidOperationException($"Tenant {tenantId} is no longer polled.");
                return await apply(eventScope.ServiceProvider.GetRequiredService<IParsedMessageApplier>());
            }, ct);

            if (result.Read > 0)
                logger.LogInformation(
                    "Tenant {TenantId}: read {Read} events from the Text Message Parser: {Applied} applied, {Skipped} skipped, {Deferred} waiting for their flight or bag, {Failed} failed, {Expired} dropped.",
                    tenantId, result.Read, result.Applied, result.Skipped, result.Deferred, result.Failed, result.Expired);
            return result.Failed == 0;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            // The parser is down or refused the request: nothing was lost, the events are still unconsumed there.
            logger.LogWarning(ex, "Polling the Text Message Parser for tenant {TenantId} failed; it is tried again.", tenantId);
            return false;
        }
    }

    private async Task<bool> PollIntoInboxAsync(string tenantId, ITextMessageParserClient client, CancellationToken ct)
    {
        var result = await pump.PumpToInboxAsync(tenantId, client, async message =>
        {
            await using var eventScope = await scopes.CreateAsync(tenantId, ct) ?? throw new InvalidOperationException($"Tenant {tenantId} is no longer polled.");
            return await eventScope.ServiceProvider.GetRequiredService<IInboxStore>().AcceptAsync(ParserEnvelopes.Source, message, ct);
        }, ct);

        if (result.Read > 0)
            logger.LogInformation(
                "Tenant {TenantId}: read {Read} events from the Text Message Parser: {Accepted} stored in the inbox, {Duplicates} there already, {Failed} failed.",
                tenantId, result.Read, result.Accepted, result.Duplicates, result.Failed);
        return result.Failed == 0;
    }
}
