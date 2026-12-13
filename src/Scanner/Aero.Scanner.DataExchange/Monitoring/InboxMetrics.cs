using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using Aero.Scanner.Application.Inbox;
using Aero.Shared.Messaging;

namespace Aero.Scanner.DataExchange.Monitoring;

/// <summary>
/// The inbox metrics of each tenant: counts and ages, tagged with the tenant id and a status or result. The gauges show what
/// the last health check measured.
/// </summary>
internal sealed class InboxMetrics
{
    public const string MeterName = "Aero.Scanner.Inbox";

    private static readonly InboxStatus[] _watched = [InboxStatus.Pending, InboxStatus.Waiting, InboxStatus.Dead, InboxStatus.Expired];
    private static readonly InboxStatus[] _open = [InboxStatus.Pending, InboxStatus.Waiting];

    // A tenant whose inbox could not be read has no measure.
    private readonly ConcurrentDictionary<string, InboxMeasure> _measures = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, bool> _degraded = new(StringComparer.OrdinalIgnoreCase);
    private readonly Counter<long> _handled;
    private readonly TimeProvider _clock;

    public InboxMetrics(IMeterFactory meters, TimeProvider clock)
    {
        _clock = clock;
        Meter = meters.Create(MeterName);
        _handled = Meter.CreateCounter<long>("aero.inbox.handled", description: "Inbox messages handled, by result.");
        Meter.CreateObservableGauge("aero.inbox.messages", Messages, description: "Open, dead and expired inbox messages.");
        Meter.CreateObservableGauge("aero.inbox.oldest.age", OldestAges, unit: "s", description: "Age of the oldest open inbox message.");
        Meter.CreateObservableGauge("aero.inbox.degraded", Degraded, description: "1 when the inbox health check of the tenant is degraded.");
    }

    public Meter Meter { get; }

    public void Handled(string tenantId, InboxRunResult run)
    {
        Add(run.Processed, "processed");
        Add(run.Skipped, "skipped");
        Add(run.Waiting, "waiting");
        Add(run.Expired, "expired");
        Add(run.Failed, "failed");
        Add(run.Dead, "dead");

        void Add(int count, string result)
        {
            if (count > 0)
                _handled.Add(count, Tag("tenant", tenantId), Tag("result", result));
        }
    }

    public void Measured(string tenantId, InboxMeasure? measure, bool degraded)
    {
        if (measure is null)
            _measures.TryRemove(tenantId, out _);
        else
            _measures[tenantId] = measure;
        _degraded[tenantId] = degraded;
    }

    /// <summary>Forgets the tenants that are no longer checked, so their last values are not reported for ever.</summary>
    public void Keep(IReadOnlyCollection<string> tenantIds)
    {
        foreach (var gone in _degraded.Keys.Except(tenantIds, StringComparer.OrdinalIgnoreCase).ToList())
        {
            _measures.TryRemove(gone, out _);
            _degraded.TryRemove(gone, out _);
        }
    }

    private List<Measurement<long>> Messages() =>
    [
        .. from tenant in _measures
           from status in _watched
           select new Measurement<long>(tenant.Value.Counts.FirstOrDefault(c => c.Status == status)?.Count ?? 0,
               Tag("tenant", tenant.Key), Tag("status", status.ToString()))
    ];

    private List<Measurement<double>> OldestAges()
    {
        var now = _clock.GetUtcNow();
        return
        [
            .. from tenant in _measures
               from status in _open
               let oldest = tenant.Value.Counts.FirstOrDefault(c => c.Status == status)?.OldestReceivedAtUtc
               select new Measurement<double>(oldest is { } at ? Math.Max(0, (now - at).TotalSeconds) : 0,
                   Tag("tenant", tenant.Key), Tag("status", status.ToString()))
        ];
    }

    private List<Measurement<int>> Degraded() =>
        [.. _degraded.Select(t => new Measurement<int>(t.Value ? 1 : 0, Tag("tenant", t.Key)))];

    private static KeyValuePair<string, object?> Tag(string name, string value) => new(name, value);
}
