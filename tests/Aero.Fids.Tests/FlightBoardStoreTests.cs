using Aero.Fids.Application;
using Aero.Fids.Application.Flights;
using Aero.Fids.Domain.Flights;
using Aero.Shared.Domain;

namespace Aero.Fids.Tests;

public class FlightBoardStoreTests
{
    private const string _tenantId = "LTBA";
    private static readonly DateTimeOffset _noon = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    private static (FlightBoardStore Store, FakeClock Clock) Create(DateTimeOffset? now = null, string zone = "UTC")
    {
        var clock = new FakeClock(now ?? _noon);
        var zones = new TenantTimeZones();
        zones.Set(_tenantId, zone);
        return (new FlightBoardStore(clock, zones), clock);
    }

    [Fact]
    public void Eviction_removes_a_landed_flight_after_the_grace_window_and_keeps_the_others()
    {
        var (store, clock) = Create();
        store.Apply(_tenantId, Flights.Make(1, status: InternalFlightStatuses.Landed));
        store.Apply(_tenantId, Flights.Make(2, status: InternalFlightStatuses.Scheduled));

        clock.Advance(TimeSpan.FromMinutes(44));
        Assert.Empty(store.Evict());

        clock.Advance(TimeSpan.FromMinutes(2));
        var evicted = Assert.Single(store.Evict());
        Assert.Equal(1, evicted.Flight.FlightId);
        Assert.Equal(_tenantId, evicted.TenantId);
        Assert.False(store.TryGetExisting(_tenantId, FlightTypes.Arrival, 1, out _));
        Assert.Equal([2L], store.GetAll(_tenantId).Select(f => f.FlightId));
        Assert.Empty(store.Evict());
    }

    [Fact]
    public void A_departed_flight_has_a_shorter_window_than_a_landed_one()
    {
        var (store, clock) = Create();
        store.Apply(_tenantId, Flights.Make(1, FlightTypes.Departure, InternalFlightStatuses.Departed));

        clock.Advance(TimeSpan.FromMinutes(31));

        Assert.Single(store.Evict());
    }

    [Fact]
    public void Reapplying_the_same_status_does_not_restart_the_grace_window()
    {
        var (store, clock) = Create();
        store.Apply(_tenantId, Flights.Make(1, status: InternalFlightStatuses.Landed));
        clock.Advance(TimeSpan.FromMinutes(40));
        store.Apply(_tenantId, Flights.Make(1, status: InternalFlightStatuses.Landed));
        clock.Advance(TimeSpan.FromMinutes(10));

        Assert.Single(store.Evict());
    }

    [Fact]
    public void Eviction_removes_flights_from_an_earlier_day_in_the_tenant_time_zone()
    {
        // 21:30 UTC on 1 Dec is 00:30 on 2 Dec in Istanbul (UTC+3). A UTC "today" would still be 1 Dec.
        var (store, clock) = Create(new DateTimeOffset(2026, 12, 1, 20, 30, 0, TimeSpan.Zero), "Europe/Istanbul");
        var evening = new DateTimeOffset(2026, 12, 1, 17, 0, 0, TimeSpan.Zero); // 20:00 local on 1 Dec
        Assert.True(store.Apply(_tenantId, Flights.Make(1, scheduled: evening, flightDate: new DateOnly(2026, 12, 1))));
        Assert.Empty(store.Evict());

        clock.Advance(TimeSpan.FromHours(1));

        var evicted = Assert.Single(store.Evict());
        Assert.Equal(1, evicted.Flight.FlightId);
    }

    [Fact]
    public void A_flight_delayed_past_local_midnight_stays_on_the_board()
    {
        var (store, _) = Create(new DateTimeOffset(2026, 12, 1, 21, 30, 0, TimeSpan.Zero), "Europe/Istanbul");
        var scheduled = new DateTimeOffset(2026, 12, 1, 20, 0, 0, TimeSpan.Zero); // 23:00 local on 1 Dec
        var estimated = new DateTimeOffset(2026, 12, 1, 21, 45, 0, TimeSpan.Zero); // 00:45 local on 2 Dec

        Assert.True(store.Apply(_tenantId, Flights.Make(1, scheduled: scheduled, estimated: estimated, flightDate: new DateOnly(2026, 12, 1))));
        Assert.Empty(store.Evict());
    }

    [Fact]
    public void A_live_update_for_an_earlier_day_is_refused_and_removes_the_existing_entry()
    {
        var (store, _) = Create();
        Assert.True(store.Apply(_tenantId, Flights.Make(1)));

        var yesterday = _noon.AddDays(-1);
        var accepted = store.Apply(_tenantId, Flights.Make(1, scheduled: yesterday));

        Assert.False(accepted);
        Assert.Empty(store.GetAll(_tenantId));
    }

    [Fact]
    public void Reads_hide_stale_entries_before_the_next_sweep()
    {
        var (store, clock) = Create();
        store.Apply(_tenantId, Flights.Make(1, status: InternalFlightStatuses.Landed));

        clock.Advance(TimeSpan.FromMinutes(50));

        Assert.Empty(store.GetBoard(_tenantId, FlightTypes.Arrival));
    }

    [Fact]
    public void ApplyIfAbsent_never_overwrites_an_entry_a_live_update_delivered_first()
    {
        var (store, _) = Create();
        var live = Flights.Make(1, resources: [new FidsResource(ResourceKinds.Gate, "A1", "OPEN", "OPN")]);
        store.Apply(_tenantId, live);

        var added = store.ApplyIfAbsent(_tenantId, Flights.Make(1, resources: [new FidsResource(ResourceKinds.Gate, "A1", null, null)]));

        Assert.False(added);
        Assert.True(store.TryGetExisting(_tenantId, FlightTypes.Arrival, 1, out var existing));
        Assert.Equal("OPEN", existing!.Resources.Single().Status);
    }

    [Fact]
    public void ApplyIfAbsent_adds_a_missing_entry_but_uses_the_same_day_filter()
    {
        var (store, _) = Create();

        Assert.True(store.ApplyIfAbsent(_tenantId, Flights.Make(1)));
        Assert.False(store.ApplyIfAbsent(_tenantId, Flights.Make(2, scheduled: _noon.AddDays(-1))));
        Assert.Equal([1L], store.GetAll(_tenantId).Select(f => f.FlightId));
    }

    [Fact]
    public void A_landed_flight_loaded_after_its_grace_window_is_not_added_and_does_not_get_a_fresh_window()
    {
        var (store, _) = Create();
        var landedLongAgo = Flights.Make(1, status: InternalFlightStatuses.Landed, scheduled: _noon.AddHours(-3));
        var landedJustNow = Flights.Make(2, status: InternalFlightStatuses.Landed, scheduled: _noon.AddMinutes(-10));

        Assert.False(store.ApplyIfAbsent(_tenantId, landedLongAgo));
        Assert.True(store.ApplyIfAbsent(_tenantId, landedJustNow));
    }

    [Fact]
    public void Remove_takes_the_flight_off_the_board_and_returns_it()
    {
        var (store, _) = Create();
        store.Apply(_tenantId, Flights.Make(1));
        store.Apply(_tenantId, Flights.Make(2));
        store.Apply(_tenantId, Flights.Make(1, FlightTypes.Departure));

        Assert.True(store.Remove(_tenantId, FlightTypes.Arrival, 1, out var removed));

        Assert.Equal(1, removed!.FlightId);
        Assert.Equal(FlightTypes.Arrival, removed.FlightType);
        Assert.False(store.TryGetExisting(_tenantId, FlightTypes.Arrival, 1, out _));
        Assert.True(store.TryGetExisting(_tenantId, FlightTypes.Departure, 1, out _));
        Assert.Equal(2, store.GetAll(_tenantId).Count);
    }

    [Fact]
    public void Remove_of_an_unknown_flight_or_tenant_returns_false()
    {
        var (store, _) = Create();
        store.Apply(_tenantId, Flights.Make(1));

        Assert.False(store.Remove(_tenantId, FlightTypes.Arrival, 99, out var missing));
        Assert.Null(missing);
        Assert.False(store.Remove("OTHER", FlightTypes.Arrival, 1, out _));
        Assert.Single(store.GetAll(_tenantId));
    }

    [Fact]
    public void Today_is_the_date_in_the_tenant_time_zone_not_in_UTC()
    {
        var instant = new DateTimeOffset(2026, 12, 1, 21, 30, 0, TimeSpan.Zero);

        Assert.Equal(new DateOnly(2026, 12, 2), TenantLocalTime.DateOf(instant, "Europe/Istanbul"));
        Assert.Equal(new DateOnly(2026, 12, 1), TenantLocalTime.DateOf(instant, "UTC"));
        Assert.Equal(new DateOnly(2026, 12, 1), TenantLocalTime.DateOf(instant, "No/SuchZone"));
    }
}
