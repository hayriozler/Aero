using Aero.Fids.Application;
using Aero.Fids.Application.Flights;
using Aero.Fids.Application.ReferenceData;
using Aero.Fids.Application.Statuses;
using Aero.Fids.Domain.Flights;
using Aero.Fids.Application.Datasets;
using Aero.Fids.Domain.ReferenceData;
using Aero.Flight.Contracts.Datasets;
using Aero.Shared.Domain;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aero.Fids.Tests;

public class FlightBoardBootstrapperTests
{
    private const string _tenantId = "LTBA";
    private static readonly DateTimeOffset _now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    private sealed class Fixture
    {
        public FakeClock Clock { get; } = new(_now);
        public FakeDatasets Api { get; } = new();
        public TenantTimeZones Zones { get; } = new();
        public FlightBoardStore Store { get; }
        public ReferenceDataStore Reference { get; }
        public FlightBoardBootstrapper Bootstrapper { get; }

        public Fixture()
        {
            Store = new FlightBoardStore(Clock, Zones);
            Reference = new ReferenceDataStore(Api, Zones, Clock, NullLogger<ReferenceDataStore>.Instance);
            Bootstrapper = new FlightBoardBootstrapper(
                Api, Reference, Store, new FakeStatusMappings(), Zones, Clock, NullLogger<FlightBoardBootstrapper>.Instance);
        }
    }

    [Fact]
    public async Task A_failed_request_is_not_cached_and_the_next_call_after_the_cooldown_asks_again_and_loads()
    {
        var f = new Fixture();
        f.Api.FlightFailure = new DatasetFailure(DatasetFailureCodes.Timeout, "No answer.", true, []);

        await f.Bootstrapper.EnsureBootstrappedAsync(_tenantId, FlightTypes.Arrival, TestContext.Current.CancellationToken);
        Assert.Equal(1, f.Api.FlightRequests);
        Assert.Empty(f.Store.GetAll(_tenantId));

        // Inside the cooldown a screen connection does not ask again.
        await f.Bootstrapper.EnsureBootstrappedAsync(_tenantId, FlightTypes.Arrival, TestContext.Current.CancellationToken);
        Assert.Equal(1, f.Api.FlightRequests);

        f.Api.FlightFailure = null;
        f.Clock.Advance(TimeSpan.FromSeconds(11));
        await f.Bootstrapper.EnsureBootstrappedAsync(_tenantId, FlightTypes.Arrival, TestContext.Current.CancellationToken);

        Assert.Equal(2, f.Api.FlightRequests);
        Assert.Equal([100L], f.Store.GetAll(_tenantId).Select(x => x.FlightId));
    }

    [Fact]
    public async Task Loaded_flights_carry_the_airport_country_and_airline_names_from_the_reference_data()
    {
        var f = new Fixture();

        await f.Bootstrapper.EnsureBootstrappedAsync(_tenantId, FlightTypes.Arrival, TestContext.Current.CancellationToken);
        await f.Bootstrapper.EnsureBootstrappedAsync(_tenantId, FlightTypes.Departure, TestContext.Current.CancellationToken);

        var flight = Assert.Single(f.Store.GetAll(_tenantId));
        Assert.Equal("Zeta East", flight.RouteAirportName);
        Assert.Equal("Zetaland", flight.RouteCountryName);
        Assert.Equal("Zeta Air", flight.AirlineName);
        Assert.Equal(1, f.Api.MetadataRequests); // one metadata request per tenant, not per flight type
    }

    [Fact]
    public async Task Loaded_flights_carry_their_code_shares_after_the_operating_designator()
    {
        var f = await Loaded(Arrival(100) with { ArrivalCodeShares = [new MergedCodeShare("LH", "900")] });

        Assert.Equal(
            [new FidsFlightDesignator("ZA", "100", "Zeta Air"), new FidsFlightDesignator("LH", "900")],
            Assert.Single(f.Store.GetAll(_tenantId)).Designators);
    }

    [Fact]
    public async Task A_board_still_loads_with_codes_when_the_reference_data_cannot_be_read()
    {
        var f = new Fixture();
        f.Api.MetadataFailure = new DatasetFailure(DatasetErrorCodes.Unavailable, "Database down.", true, []);

        await f.Bootstrapper.EnsureBootstrappedAsync(_tenantId, FlightTypes.Arrival, TestContext.Current.CancellationToken);

        var flight = Assert.Single(f.Store.GetAll(_tenantId));
        Assert.Equal("ZME", flight.RouteAirportCode);
        Assert.Null(flight.RouteAirportName);
        Assert.False(f.Reference.IsLoaded(_tenantId));
    }

    [Fact]
    public async Task A_second_call_does_not_ask_again()
    {
        var f = new Fixture();

        await f.Bootstrapper.EnsureBootstrappedAsync(_tenantId, FlightTypes.Arrival, TestContext.Current.CancellationToken);
        await f.Bootstrapper.EnsureBootstrappedAsync(_tenantId, FlightTypes.Arrival, TestContext.Current.CancellationToken);
        await f.Bootstrapper.EnsureBootstrappedAsync(_tenantId, FlightTypes.Departure, TestContext.Current.CancellationToken);

        Assert.Equal(2, f.Api.FlightRequests); // one load per flight type
    }

    [Fact]
    public async Task Concurrent_callers_share_one_request()
    {
        var f = new Fixture();

        await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => f.Bootstrapper.EnsureBootstrappedAsync(_tenantId, FlightTypes.Arrival, default)));

        Assert.Equal(1, f.Api.FlightRequests);
    }

    [Fact]
    public async Task The_load_does_not_overwrite_state_a_live_update_already_delivered()
    {
        var f = new Fixture();
        var live = Flights.Make(100, resources: [new FidsResource(ResourceKinds.Gate, "A1", InternalResourceStatuses.Open, "OPN")]);
        f.Store.Apply(_tenantId, live);

        await f.Bootstrapper.EnsureBootstrappedAsync(_tenantId, FlightTypes.Arrival, TestContext.Current.CancellationToken);

        Assert.True(f.Store.TryGetExisting(_tenantId, FlightTypes.Arrival, 100, out var existing));
        Assert.Equal(InternalResourceStatuses.Open, existing!.Resources.Single().Status);
        Assert.Equal("OPN", existing.Resources.Single().ExternalStatus);
    }

    [Fact]
    public async Task The_load_asks_for_the_tenant_local_days_one_direction_and_no_status_filter()
    {
        var f = new Fixture();
        f.Api.TimeZone = "Africa/Nairobi";
        f.Clock.Advance(TimeSpan.FromHours(9.5)); // 21:30 UTC on 2 Dec = 00:30 on 3 Dec in Zeta North

        await f.Bootstrapper.EnsureBootstrappedAsync(_tenantId, FlightTypes.Arrival, TestContext.Current.CancellationToken);

        var filters = Assert.Single(f.Api.FlightFilters);
        Assert.Equal(new DateOnly(2026, 12, 2), filters.StartDate);
        Assert.Equal(new DateOnly(2026, 12, 4), filters.EndDate);
        Assert.Equal("A", filters.Direction);
        Assert.Equal(["J"], filters.FlightTypeCodes);
        Assert.Empty(filters.Statuses!);
        Assert.Empty(filters.Resources!);
        Assert.Equal("Africa/Nairobi", f.Zones.Get(_tenantId));
    }

    [Fact]
    public async Task A_caller_that_cancels_stops_waiting_but_does_not_cancel_the_shared_load()
    {
        var f = new Fixture();
        f.Api.Gate = new TaskCompletionSource();
        using var cts = new CancellationTokenSource();

        var first = f.Bootstrapper.EnsureBootstrappedAsync(_tenantId, FlightTypes.Arrival, cts.Token);
        await Task.Delay(50, TestContext.Current.CancellationToken);
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);

        var second = f.Bootstrapper.EnsureBootstrappedAsync(_tenantId, FlightTypes.Arrival, TestContext.Current.CancellationToken);
        f.Api.Gate.SetResult();
        await second;

        Assert.Equal(1, f.Api.FlightRequests);
        Assert.Single(f.Store.GetAll(_tenantId));
    }

    private static MergedFlightRow Arrival(long id, string? gates = "A1", string? number = "100") => new(
        id, null, $"ZA{number}", "ZA", number, null, null, new DateOnly(2026, 12, 2), "SKD", null,
        _now, null, null, null, null, "ZME", null, gates, null, null, null, null, null, null, null, null, null);

    private static async Task<Fixture> Loaded(params MergedFlightRow[] arrivals)
    {
        var f = new Fixture();
        f.Api.Rows = type => type == FlightTypes.Arrival ? arrivals : [];
        await f.Bootstrapper.EnsureBootstrappedAsync(_tenantId, FlightTypes.Arrival, TestContext.Current.CancellationToken);
        return f;
    }

    private static Task<BoardReloadResult> Reload(Fixture f) => f.Bootstrapper.ReloadAsync(_tenantId, TestContext.Current.CancellationToken);

    [Fact]
    public async Task A_reload_adds_updates_and_removes_flights_and_counts_them()
    {
        var f = await Loaded(Arrival(100), Arrival(101));
        f.Api.Rows = type => type == FlightTypes.Arrival
            ? [Arrival(100, gates: "B2"), Arrival(102), Arrival(103, number: null)]
            : [];

        var result = await Reload(f);

        Assert.Null(result.Error);
        Assert.Equal([100L, 102L], f.Store.GetAll(_tenantId).Select(x => x.FlightId).Order());
        Assert.True(f.Store.TryGetExisting(_tenantId, FlightTypes.Arrival, 100, out var updated));
        Assert.Equal("B2", updated!.Resources.Single().Code);
        Assert.Equal(new BoardReloadCounts(3, 2, 0, 0, 1), result.Arrivals);
        Assert.Equal(new BoardReloadCounts(0, 0, 0, 0, 0), result.Departures);
        Assert.Equal([100L, 101L], result.Previous!.Select(x => x.FlightId).Order());
        Assert.Equal(2, f.Api.MetadataRequests); // the reference data was requested again
    }

    [Fact]
    public async Task A_reload_keeps_live_updates_that_arrive_while_it_loads()
    {
        var f = await Loaded(Arrival(100), Arrival(101));
        f.Api.WhileLoading = () =>
        {
            f.Api.WhileLoading = null;
            f.Store.Apply(_tenantId, Flights.Make(100, resources: [new FidsResource(ResourceKinds.Gate, "C3", null, null)]));
            f.Store.Apply(_tenantId, Flights.Make(200));
            f.Store.Remove(_tenantId, FlightTypes.Arrival, 101, out _);
        };

        await Reload(f);

        Assert.Equal([100L, 200L], f.Store.GetAll(_tenantId).Select(x => x.FlightId).Order());
        Assert.True(f.Store.TryGetExisting(_tenantId, FlightTypes.Arrival, 100, out var live));
        Assert.Equal("C3", live!.Resources.Single().Code);
    }

    [Fact]
    public async Task A_reload_keeps_the_resource_statuses_the_rows_do_not_have()
    {
        var f = await Loaded(Arrival(100));
        f.Store.Apply(_tenantId, Flights.Make(100, resources: [new FidsResource(ResourceKinds.Gate, "A1", InternalResourceStatuses.Open, "OPN")]));

        await Reload(f);

        var flight = Assert.Single(f.Store.GetAll(_tenantId));
        Assert.Equal("OPN", flight.Resources.Single().ExternalStatus);
    }

    [Fact]
    public async Task A_reload_takes_the_code_shares_from_the_rows_and_drops_the_ones_they_no_longer_have()
    {
        var f = await Loaded(Arrival(100) with { ArrivalCodeShares = [new("LH", "900"), new("OS", "800")] });
        f.Api.Rows = type => type == FlightTypes.Arrival ? [Arrival(100) with { ArrivalCodeShares = [new("LH", "900")] }] : [];

        await Reload(f);

        Assert.Equal(["ZA100", "LH900"], Codes());

        f.Api.Rows = type => type == FlightTypes.Arrival ? [Arrival(100)] : [];

        await Reload(f);

        Assert.Equal(["ZA100"], Codes());

        IEnumerable<string> Codes() =>
            Assert.Single(f.Store.GetAll(_tenantId)).Designators.Select(d => d.AirlineCode + d.FlightNumber);
    }

    [Fact]
    public async Task Flights_dated_yesterday_are_loaded_and_the_board_rule_keeps_those_timed_today()
    {
        var yesterday = new DateOnly(2026, 12, 1);
        var timedToday = Arrival(100) with { FlightDate = yesterday };
        var timedYesterday = Arrival(101) with { FlightDate = yesterday, Sta = _now.AddDays(-1) };

        var f = await Loaded(timedToday, timedYesterday);

        Assert.Equal(new DateOnly(2026, 12, 1), Assert.Single(f.Api.FlightFilters).StartDate);
        Assert.Equal(100, Assert.Single(f.Store.GetAll(_tenantId)).FlightId);

        var result = await Reload(f);

        Assert.Equal(yesterday, result.From);
        Assert.Equal(new BoardReloadCounts(2, 1, 0, 1, 0), result.Arrivals);
        Assert.Equal(100, Assert.Single(f.Store.GetAll(_tenantId)).FlightId);

        f.Api.Rows = _ => [];
        await Reload(f);

        Assert.Empty(f.Store.GetAll(_tenantId)); // yesterday was asked for, so a flight missing from the answer is gone
    }

    [Fact]
    public async Task A_reload_keeps_a_flight_of_a_day_it_does_not_ask_for()
    {
        var f = await Loaded();
        f.Store.Apply(_tenantId, Flights.Make(300, flightDate: new DateOnly(2026, 11, 30), estimated: _now.AddHours(1)));

        await Reload(f);

        Assert.Single(f.Store.GetAll(_tenantId));
    }

    [Fact]
    public async Task A_failed_reload_keeps_the_board_and_says_the_code_and_the_reasons()
    {
        var f = await Loaded(Arrival(100));
        f.Api.FlightFailure = new DatasetFailure(
            DatasetErrorCodes.ValidationFailed, "The request is not valid. See details.", false,
            ["filters.endDate: endDate is 6 days after startDate; the maximum is 3."]);

        var result = await Reload(f);

        Assert.Equal("The request is not valid. See details.", result.Error);
        Assert.Equal(DatasetErrorCodes.ValidationFailed, result.ErrorCode);
        Assert.Equal(["filters.endDate: endDate is 6 days after startDate; the maximum is 3."], result.Reasons);
        Assert.Null(result.Arrivals);
        Assert.True(f.Store.TryGetExisting(_tenantId, FlightTypes.Arrival, 100, out _));
    }

    [Fact]
    public async Task A_reload_that_gets_no_answer_says_timeout_and_keeps_the_board()
    {
        var f = await Loaded(Arrival(100));
        f.Api.FlightFailure = new DatasetFailure(DatasetFailureCodes.Timeout, "No answer from Flight within 30 seconds.", true, []);

        var result = await Reload(f);

        Assert.Equal(DatasetFailureCodes.Timeout, result.ErrorCode);
        Assert.True(f.Store.TryGetExisting(_tenantId, FlightTypes.Arrival, 100, out _));
    }

    [Fact]
    public async Task A_reload_with_a_failed_reference_request_still_reloads_the_flights_and_says_so()
    {
        var f = await Loaded(Arrival(100));
        f.Api.MetadataFailure = new DatasetFailure(DatasetErrorCodes.Unavailable, "Database down.", true, []);
        f.Api.Rows = type => type == FlightTypes.Arrival ? [Arrival(100), Arrival(102)] : [];

        var result = await Reload(f);

        Assert.Null(result.Error);
        Assert.False(result.ReferenceRefreshed);
        Assert.Equal(2, f.Store.GetAll(_tenantId).Count);
        Assert.Equal("Zeta East", f.Reference.Get(_tenantId).FindAirport("ZME")?.Name); // the names loaded before stay
    }

    [Fact]
    public async Task The_first_request_uses_utc_days_until_the_time_zone_is_known_and_is_repeated_when_the_local_day_differs()
    {
        var f = new Fixture();
        f.Api.TimeZone = "Africa/Nairobi";
        f.Api.MetadataFailure = new DatasetFailure(DatasetErrorCodes.Unavailable, "Database down.", true, []);
        f.Clock.Advance(TimeSpan.FromHours(9.5)); // 21:30 UTC on 2 Dec = 00:30 on 3 Dec in Zeta North

        await f.Bootstrapper.EnsureBootstrappedAsync(_tenantId, FlightTypes.Arrival, TestContext.Current.CancellationToken);

        Assert.Equal([new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 2)], f.Api.FlightFilters.Select(x => x.StartDate!.Value));
        Assert.Equal("Africa/Nairobi", f.Zones.Get(_tenantId));
    }

    private sealed class FakeDatasets : IDatasetClient
    {
        private int _flightRequests;
        private int _metadataRequests;
        private readonly List<DatasetFilters> _filters = [];

        public DatasetFailure? FlightFailure { get; set; }
        public DatasetFailure? MetadataFailure { get; set; }
        // What the flights dataset answers for each direction; one flight (100, at gate A1) unless a test sets its own.
        public Func<string, IReadOnlyList<MergedFlightRow>>? Rows { get; set; }
        public Action? WhileLoading { get; set; }
        public string TimeZone { get; set; } = "UTC";
        public TaskCompletionSource? Gate { get; set; }
        public int FlightRequests => _flightRequests;
        public int MetadataRequests => _metadataRequests;
        public IReadOnlyList<DatasetFilters> FlightFilters { get { lock (_filters) return [.. _filters]; } }

        public async Task<DatasetResult<T>> RequestAsync<T>(string tenantId, string dataset, DatasetFilters filters, CancellationToken ct)
        {
            if (dataset == DatasetNames.Metadata)
            {
                Interlocked.Increment(ref _metadataRequests);
                return Result<T>(MetadataFailure, new ReferenceDatasetData(
                    [new AirportInfo("ZME", "ZME", "ZZME", "Zeta East", "Zeta East", "ZZ")],
                    [new AirlineInfo("ZA", "ZA", "ZTA", "ZETA AIR", "Zeta Air")],
                    [new CountryInfo("ZZ", "Zetaland")], [], [], [], [], [], []));
            }

            Interlocked.Increment(ref _flightRequests);
            lock (_filters) _filters.Add(filters);
            if (Gate is { } gate)
                await gate.Task.WaitAsync(ct);
            if (FlightFailure is null)
                WhileLoading?.Invoke();
            var direction = filters.Direction == "A" ? FlightTypes.Arrival : FlightTypes.Departure;
            return Result<T>(FlightFailure, Rows?.Invoke(direction).ToList() ?? [Arrival(100)]);
        }

        private DatasetResult<T> Result<T>(DatasetFailure? failure, object data) => failure is null
            ? new((T)data, TimeZone, 0, null)
            : new(default, null, 0, failure);
    }

    private sealed class FakeStatusMappings : IStatusMappingRegistry
    {
        private static readonly StatusMapper _mapper = StatusMapper.Build(
            [StatusMapping.Create(StatusMappingDimensions.Flight, null, "SKD", InternalFlightStatuses.Scheduled)]);

        public Task<StatusMapper> GetMapperAsync(string tenantId, CancellationToken ct) => Task.FromResult(_mapper);

        public void Invalidate(string tenantId) { }
    }
}
