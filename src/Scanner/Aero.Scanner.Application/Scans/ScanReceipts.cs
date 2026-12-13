using System.Text.Json;
using Aero.Scanner.Application.Interfaces;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Contracts.Messaging;
using Aero.Shared.Messaging;
using Microsoft.EntityFrameworkCore;

namespace Aero.Scanner.Application.Scans;

/// <summary>One handheld action that carries a scan id.</summary>
/// <param name="Source">Who scanned. A scan id is only compared with ids of the same source.</param>
/// <param name="ScanId">The id the handheld made for the action.</param>
/// <param name="Type">One of the <c>scan.*</c> <see cref="MessageTypes"/>.</param>
/// <param name="Bag">The bag acted on, departure and arrival told apart.</param>
/// <param name="Data">Kept with the receipt. No passenger data.</param>
public sealed record ScanReceipt(string Source, Guid ScanId, string Type, string Bag, object Data);

/// <summary>
/// Makes a handheld action with a scan id take effect once. The receipt is an inbox row, written in the transaction of the action:
/// it stays only when the action was applied, so a refused or failed one is judged again when it is sent again.
/// </summary>
/// <remarks>
/// A receipt lasts as long as the inbox keeps processed rows (<see cref="InboxOptions.ProcessedRetention"/>, 30 days).
/// </remarks>
public sealed class ScanReceipts(IScannerDbContext db, IInboxStore inbox, ITenantContext tenant, TimeProvider clock)
{
    /// <param name="scan">The receipt of this action.</param>
    /// <param name="apply">Does the action and saves it.</param>
    /// <param name="applied">Whether a result of <paramref name="apply"/> changed something that must be kept.</param>
    /// <param name="repeated">The answer when the action has been applied before; it must change nothing.</param>
    /// <param name="usedElsewhere">The answer when the source has used this scan id for another action or bag.</param>
    /// <param name="ct">Cancels the action.</param>
    public Task<T> OnceAsync<T>(ScanReceipt scan, Func<Task<T>> apply, Func<T, bool> applied, Func<Task<T>> repeated,
        Func<T> usedElsewhere, CancellationToken ct)
    {
        var message = new MessageEnvelope(scan.ScanId, scan.Type, 1, tenant.TenantId, clock.GetUtcNow(), scan.Bag,
            null, null, false, JsonSerializer.SerializeToElement(scan.Data, JsonSerializerOptions.Web));

        // The strategy runs all of it again after a transient database error, also when a commit got through but its answer did not.
        return inbox.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await inbox.BeginTransactionAsync(ct);

            // A second request with this id waits here until the first one has committed or rolled back.
            if (!await inbox.AcceptProcessedAsync(scan.Source, message, ct))
            {
                var first = await db.InboxMessageSet
                    .Where(m => m.Source == scan.Source && m.MessageId == scan.ScanId)
                    .Select(m => new { m.Type, m.OrderingKey })
                    .SingleAsync(ct);
                return first.Type == scan.Type && first.OrderingKey == scan.Bag ? await repeated() : usedElsewhere();
            }

            var result = await apply();
            if (applied(result))
                await transaction.CommitAsync(ct);
            return result;
        });
    }
}
