using Aero.Fids.Domain.Flights;
using Aero.Shared.Domain;
using System.Collections.Concurrent;

namespace Aero.Fids.Application.Flights;

public sealed record EvictedFlight(string TenantId, FidsFlight Flight);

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

        // A flight that is already landed or departed when we load it has been in that state for an unknown time;
        // age it from its own time so it does not get a fresh grace window on every restart.
        var candidate = new BoardEntry(entry, IsTerminal(entry) ? entry.EstimatedTime ?? entry.ScheduledTime : now);
        if (IsSettledPastGraceWindow(candidate, now))
            return false;

        var board = _byTenant.GetOrAdd(tenantId, _ => new());
        return board.TryAdd((entry.FlightType, entry.FlightId), candidate);
    }

    public bool Remove(string tenantId, string flightType, long flightId, out FidsFlight? removed)
    {
        removed = null;
        if (!_byTenant.TryGetValue(tenantId, out var board) || !board.TryRemove((flightType, flightId), out var entry))
            return false;

        removed = entry.Flight;
        return true;
    }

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
