using System.Collections.Concurrent;

namespace Aero.Scanner.DataExchange.AeroFlightSource;

// Remembers which flights a live update (aeroflight.events) touched and when, so that the start-up load, which is a snapshot taken
// earlier, never overwrites them with older data.
internal sealed class LiveFlightChanges(TimeProvider clock)
{
    private static readonly TimeSpan _keep = TimeSpan.FromHours(1);
    private readonly ConcurrentDictionary<(string Tenant, string Direction, string RemoteId), DateTimeOffset> _changes = new();

    public void Record(string tenantId, string direction, string remoteId)
    {
        var now = clock.GetUtcNow();
        _changes[(tenantId.ToUpperInvariant(), direction, remoteId)] = now;
        foreach (var (key, at) in _changes)
            if (now - at > _keep)
                _changes.TryRemove(key, out _);
    }

    /// <summary>True when a live update of the flight was applied at or after the given time.</summary>
    public bool ChangedSince(string tenantId, string direction, string remoteId, DateTimeOffset since) =>
        _changes.TryGetValue((tenantId.ToUpperInvariant(), direction, remoteId), out var at) && at >= since;
}
