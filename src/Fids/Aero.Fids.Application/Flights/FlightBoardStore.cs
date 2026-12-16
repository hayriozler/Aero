using Aero.Fids.Domain.Flights;
using Aero.Shared.Domain;
using System.Collections.Concurrent;

namespace Aero.Fids.Application.Flights;

public sealed record EvictedFlight(string TenantId, FidsFlight Flight);

/// <summary>
/// The flights live updates touched since <see cref="IFlightBoardStore.TrackLiveChanges"/>, so that a reload does
/// not overwrite or bring back what is newer than the rows it loaded. Dispose it to stop recording.
/// </summary>
public sealed class LiveChanges(string tenantId, Action<LiveChanges> stop) : IDisposable
{
    public string TenantId { get; } = tenantId;
    internal HashSet<(string FlightType, long FlightId)> Touched { get; } = [];

    public void Dispose() => stop(this);
}

/// <summary>
/// What a reload did: the flights the board held before it, and the loaded flights a board does not show because they
/// landed or departed too long ago or their day is not today or tomorrow.
/// </summary>
public sealed record BoardMerge(
    IReadOnlyList<FidsFlight> Previous, IReadOnlyList<FidsFlight> Settled, IReadOnlyList<FidsFlight> OutsideWindow);

public interface IFlightBoardStore
{
    /// <summary>
    /// Applies a live update, replacing any existing entry. Returns false when the flight does not belong on a board
    /// (see <see cref="FlightBoardStore.IsOnBoard"/>); an existing entry for it is then removed.
    /// </summary>
    bool Apply(string tenantId, FidsFlight entry);

    /// <summary>
    /// Applies a row loaded from the Flight API only when the store has no entry for the flight, so a load never
    /// overwrites state that a live update delivered first. Returns true when the entry was added.
    /// </summary>
    bool ApplyIfAbsent(string tenantId, FidsFlight entry);

    bool Remove(string tenantId, string flightType, long flightId, out FidsFlight? removed);

    /// <summary>Starts recording live updates of a tenant; call it before loading the rows of a reload.</summary>
    LiveChanges TrackLiveChanges(string tenantId);

    /// <summary>
    /// Makes the board match the flights loaded from the Flight API: adds and updates them, and removes flights dated
    /// <paramref name="from"/> to <paramref name="to"/> that were not loaded. Flights a live update touched since
    /// <paramref name="since"/> stay as they are. Resource statuses of a flight are kept,
    /// since the loaded rows do not have them.
    /// </summary>
    BoardMerge Merge(LiveChanges since, IReadOnlyList<FidsFlight> loaded, DateOnly from, DateOnly to);

    bool TryGetExisting(string tenantId, string flightType, long flightId, out FidsFlight? existing);
    IReadOnlyList<FidsFlight> GetBoard(string tenantId, string flightType);
    IReadOnlyList<FidsFlight> GetAll(string tenantId);

    /// <summary>Removes entries that are past their grace window or on an earlier day, and returns them.</summary>
    IReadOnlyList<EvictedFlight> Evict();

    IReadOnlyCollection<string> Tenants { get; }

    /// <summary>
    /// Replaces every stored flight of a tenant with <paramref name="update"/> applied to it, keeping when its status
    /// last changed. Returns how many flights changed.
    /// </summary>
    int Refresh(string tenantId, Func<FidsFlight, FidsFlight> update);
}

public sealed class FlightBoardStore(TimeProvider clock, ITenantTimeZones timeZones) : IFlightBoardStore
{
    private static readonly TimeSpan _landedGraceWindow = TimeSpan.FromMinutes(45);
    private static readonly TimeSpan _departedGraceWindow = TimeSpan.FromMinutes(30);

    private readonly ConcurrentDictionary<string, ConcurrentDictionary<(string FlightType, long FlightId), BoardEntry>> _byTenant =
        new(StringComparer.OrdinalIgnoreCase);

    // Live updates and merges take turns, so a merge sees every live change made before it writes.
    private readonly Lock _writes = new();
    private readonly List<LiveChanges> _tracking = [];

    /// <summary>
    /// The one rule for what a board holds, used by the initial load, the live path, reads and eviction: the flight's
    /// day (its flight date and the tenant-local date of its estimated or scheduled time) must overlap
    /// today and tomorrow, where "today" is the date in the tenant time zone.
    /// </summary>
    public static bool IsOnBoard(FidsFlight flight, DateOnly today, string tenantTimeZoneId)
    {
        var timeDay = TenantLocalTime.DateOf(flight.EstimatedTime ?? flight.ScheduledTime, tenantTimeZoneId);
        var first = flight.FlightDate < timeDay ? flight.FlightDate : timeDay;
        var last = flight.FlightDate > timeDay ? flight.FlightDate : timeDay;
        return last >= today && first <= today.AddDays(1);
    }

    public bool Apply(string tenantId, FidsFlight entry)
    {
        var board = _byTenant.GetOrAdd(tenantId, _ => new());
        var key = (entry.FlightType, entry.FlightId);
        var now = clock.GetUtcNow();
        using var writing = _writes.EnterScope();
        RecordLiveChange(tenantId, key);

        if (!IsOnBoard(entry, TodayFor(tenantId, now), timeZones.Get(tenantId)))
        {
            board.TryRemove(key, out _);
            return false;
        }

        // StatusSince only moves forward when the status actually changes — reapplying the same
        // status (e.g. a delta that touched an unrelated field) must not restart its grace window.
        var statusSince = board.TryGetValue(key, out var existing) && existing.Flight.Status == entry.Status
            ? existing.StatusSince
            : now;

        board[key] = new BoardEntry(entry, statusSince);
        return true;
    }

    public bool ApplyIfAbsent(string tenantId, FidsFlight entry)
    {
        var now = clock.GetUtcNow();
        if (!IsOnBoard(entry, TodayFor(tenantId, now), timeZones.Get(tenantId)))
            return false;

        var candidate = Loaded(entry, now);
        if (IsSettledPastGraceWindow(candidate, now))
            return false;

        var board = _byTenant.GetOrAdd(tenantId, _ => new());
        return board.TryAdd((entry.FlightType, entry.FlightId), candidate);
    }

    public bool Remove(string tenantId, string flightType, long flightId, out FidsFlight? removed)
    {
        removed = null;
        using var writing = _writes.EnterScope();
        // Also for a flight that is not stored: rows being loaded may still have it.
        RecordLiveChange(tenantId, (flightType, flightId));
        if (!_byTenant.TryGetValue(tenantId, out var board) || !board.TryRemove((flightType, flightId), out var entry))
            return false;

        removed = entry.Flight;
        return true;
    }

    public LiveChanges TrackLiveChanges(string tenantId)
    {
        var changes = new LiveChanges(tenantId, StopTracking);
        using (_writes.EnterScope())
            _tracking.Add(changes);
        return changes;
    }

    public BoardMerge Merge(LiveChanges since, IReadOnlyList<FidsFlight> loaded, DateOnly from, DateOnly to)
    {
        var tenantId = since.TenantId;
        var now = clock.GetUtcNow();
        var today = TodayFor(tenantId, now);
        var zone = timeZones.Get(tenantId);
        List<FidsFlight> settled = [], outsideWindow = [];
        var keys = new HashSet<(string, long)>();

        using var writing = _writes.EnterScope();
        var board = _byTenant.GetOrAdd(tenantId, _ => new());
        List<FidsFlight> previous = [.. board.Values.Select(e => e.Flight)];

        foreach (var flight in loaded)
        {
            var key = (flight.FlightType, flight.FlightId);
            if (!keys.Add(key) || since.Touched.Contains(key))
                continue;

            var exists = board.TryGetValue(key, out var existing);
            var updated = exists ? KeepLiveDetail(existing.Flight, flight) : flight;
            var candidate = exists && existing.Flight.Status == updated.Status
                ? existing with { Flight = updated }
                : Loaded(updated, now);

            if (!IsOnBoard(updated, today, zone))
                outsideWindow.Add(updated);
            else if (IsSettledPastGraceWindow(candidate, now))
                settled.Add(updated);
            else
            {
                board[key] = candidate;
                continue;
            }

            board.TryRemove(key, out _);
        }

        // Only days that were asked for: a flight of an earlier day that is still on the board was not in the answer.
        foreach (var (key, entry) in board)
        {
            if (!keys.Contains(key) && !since.Touched.Contains(key) && entry.Flight.FlightDate >= from && entry.Flight.FlightDate <= to)
                board.TryRemove(key, out _);
        }

        return new BoardMerge(previous, settled, outsideWindow);
    }

    private void StopTracking(LiveChanges changes)
    {
        using (_writes.EnterScope())
            _tracking.Remove(changes);
    }

    private void RecordLiveChange(string tenantId, (string, long) key)
    {
        foreach (var changes in _tracking)
        {
            if (string.Equals(changes.TenantId, tenantId, StringComparison.OrdinalIgnoreCase))
                changes.Touched.Add(key);
        }
    }

    // A flight that is already landed or departed when we load it has been in that state for an unknown time;
    // age it from its own time so it does not get a fresh grace window on every restart.
    private static BoardEntry Loaded(FidsFlight flight, DateTimeOffset now) =>
        new(flight, IsTerminal(flight) ? flight.EstimatedTime ?? flight.ScheduledTime : now);

    // The Flight API rows carry resource codes without their status.
    private static FidsFlight KeepLiveDetail(FidsFlight existing, FidsFlight loaded) => loaded with
    {
        Resources = [.. loaded.Resources.Select(r => existing.Resources.FirstOrDefault(e =>
            e.Kind == r.Kind && string.Equals(e.Code, r.Code, StringComparison.OrdinalIgnoreCase)) ?? r)],
    };

    public bool TryGetExisting(string tenantId, string flightType, long flightId, out FidsFlight? existing)
    {
        existing = _byTenant.TryGetValue(tenantId, out var board) && board.TryGetValue((flightType, flightId), out var entry)
            ? entry.Flight
            : null;
        return existing is not null;
    }

    public IReadOnlyList<FidsFlight> GetBoard(string tenantId, string flightType) =>
        Filter(tenantId, e => string.Equals(e.Flight.FlightType, flightType, StringComparison.OrdinalIgnoreCase));

    public IReadOnlyList<FidsFlight> GetAll(string tenantId) => Filter(tenantId, static _ => true);

    public IReadOnlyCollection<string> Tenants => [.. _byTenant.Keys];

    public int Refresh(string tenantId, Func<FidsFlight, FidsFlight> update)
    {
        if (!_byTenant.TryGetValue(tenantId, out var board))
            return 0;

        var changed = 0;
        foreach (var (key, entry) in board)
        {
            var updated = update(entry.Flight);
            // TryUpdate leaves alone an entry that a live update replaced meanwhile.
            if (!Equals(updated, entry.Flight) && board.TryUpdate(key, entry with { Flight = updated }, entry))
                changed++;
        }

        return changed;
    }

    public IReadOnlyList<EvictedFlight> Evict()
    {
        var now = clock.GetUtcNow();
        var evicted = new List<EvictedFlight>();

        foreach (var (tenantId, board) in _byTenant)
        {
            var today = TodayFor(tenantId, now);
            var zone = timeZones.Get(tenantId);
            foreach (var pair in board)
            {
                if (IsVisible(pair.Value, today, zone, now))
                    continue;

                // Removing the exact pair keeps a concurrent live update that just replaced the entry.
                if (board.TryRemove(pair))
                    evicted.Add(new EvictedFlight(tenantId, pair.Value.Flight));
            }
        }

        return evicted;
    }

    private IReadOnlyList<FidsFlight> Filter(string tenantId, Func<BoardEntry, bool> predicate)
    {
        if (!_byTenant.TryGetValue(tenantId, out var board))
            return [];

        var now = clock.GetUtcNow();
        var today = TodayFor(tenantId, now);
        var zone = timeZones.Get(tenantId);
        return [.. board.Values
                .Where(predicate)
                .Where(e => IsVisible(e, today, zone, now))
                .Select(e => e.Flight)
                .OrderBy(f => f.ScheduledTime)];
    }

    private DateOnly TodayFor(string tenantId, DateTimeOffset now) => TenantLocalTime.DateOf(now, timeZones.Get(tenantId));

    private static bool IsVisible(BoardEntry entry, DateOnly today, string zone, DateTimeOffset now) =>
        IsOnBoard(entry.Flight, today, zone) && !IsSettledPastGraceWindow(entry, now);

    private static bool IsTerminal(FidsFlight flight) =>
        flight.Status == InternalFlightStatuses.Completed
        || flight.Status == (flight.FlightType == FlightTypes.Arrival ? InternalFlightStatuses.Landed : InternalFlightStatuses.Departed);

    private static bool IsSettledPastGraceWindow(BoardEntry entry, DateTimeOffset now)
    {
        var graceWindow = entry.Flight.FlightType == FlightTypes.Arrival ? _landedGraceWindow : _departedGraceWindow;
        return IsTerminal(entry.Flight) && now - entry.StatusSince > graceWindow;
    }

    private readonly record struct BoardEntry(FidsFlight Flight, DateTimeOffset StatusSince);
}
