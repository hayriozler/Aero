using Aero.Fids.Application;
using Aero.Fids.Application.Flights;
using Aero.Fids.Application.ReferenceData;
using Aero.Fids.Application.Statuses;
using Aero.Fids.Domain.Flights;
using Aero.Shared.Contracts.Responses;
using Aero.Shared.Domain;
using Microsoft.Extensions.Logging.Abstractions;
using System.Net;

namespace Aero.Fids.Tests;

public class FlightBoardBootstrapperTests
{
    private const string _tenantId = "LTBA";
    private static readonly DateTimeOffset _now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    private sealed class Fixture
    {
        public FakeClock Clock { get; } = new(_now);
        public FakeFlightApi Api { get; } = new();
        public TenantTimeZones Zones { get; } = new();
        public FlightBoardStore Store { get; }
        public ReferenceDataStore Reference { get; }
        public FlightBoardBootstrapper Bootstrapper { get; }

        public Fixture(string? secret = "s3cret")
        {
            var http = new FakeHttpClients(Api);
            var sessions = new FlightApiSessions(http, new FlightApiClientSettings(secret), Zones, Clock, NullLogger<FlightApiSessions>.Instance);
            Store = new FlightBoardStore(Clock, Zones);
            Reference = new ReferenceDataStore(http, sessions, Clock, NullLogger<ReferenceDataStore>.Instance);
            Bootstrapper = new FlightBoardBootstrapper(
                http, sessions, Reference, Store, new FakeStatusMappings(), Clock, NullLogger<FlightBoardBootstrapper>.Instance);
        }
    }

    [Fact]
    public async Task A_failed_login_is_not_cached_and_the_next_call_after_the_cooldown_logs_in_again_and_loads()
    {
        var f = new Fixture();
        f.Api.FailLogins = true;

        await f.Bootstrapper.EnsureBootstrappedAsync(_tenantId, FlightTypes.Arrival, TestContext.Current.CancellationToken);
        Assert.Equal(1, f.Api.Logins);
        Assert.Empty(f.Store.GetAll(_tenantId));

        // Inside the cooldown a screen connection does not hammer the API.
        await f.Bootstrapper.EnsureBootstrappedAsync(_tenantId, FlightTypes.Arrival, TestContext.Current.CancellationToken);
        Assert.Equal(1, f.Api.Logins);

        f.Api.FailLogins = false;
        f.Clock.Advance(TimeSpan.FromSeconds(11));
        await f.Bootstrapper.EnsureBootstrappedAsync(_tenantId, FlightTypes.Arrival, TestContext.Current.CancellationToken);

        Assert.Equal(2, f.Api.Logins);
        Assert.Equal([100L], f.Store.GetAll(_tenantId).Select(x => x.FlightId));
    }

    [Fact]
    public async Task A_failed_load_is_retried_with_the_session_it_already_has()
    {
        var f = new Fixture();
        f.Api.FailFlights = true;
        await f.Bootstrapper.EnsureBootstrappedAsync(_tenantId, FlightTypes.Arrival, TestContext.Current.CancellationToken);
        Assert.Empty(f.Store.GetAll(_tenantId));

        f.Api.FailFlights = false;
        f.Clock.Advance(TimeSpan.FromSeconds(11));
        await f.Bootstrapper.EnsureBootstrappedAsync(_tenantId, FlightTypes.Arrival, TestContext.Current.CancellationToken);

        Assert.Equal(1, f.Api.Logins);
        Assert.Single(f.Store.GetAll(_tenantId));
    }

    [Fact]
    public async Task A_missing_client_app_is_not_cached_forever()
    {
        var f = new Fixture(secret: null);
        await f.Bootstrapper.EnsureBootstrappedAsync(_tenantId, FlightTypes.Arrival, TestContext.Current.CancellationToken);
        Assert.Equal(0, f.Api.Logins);
        Assert.Empty(f.Store.GetAll(_tenantId));
    }

    [Fact]
    public async Task Loaded_flights_carry_the_airport_country_and_airline_names_from_the_reference_data()
    {
        var f = new Fixture();

        await f.Bootstrapper.EnsureBootstrappedAsync(_tenantId, FlightTypes.Arrival, TestContext.Current.CancellationToken);
        await f.Bootstrapper.EnsureBootstrappedAsync(_tenantId, FlightTypes.Departure, TestContext.Current.CancellationToken);

        var flight = Assert.Single(f.Store.GetAll(_tenantId));
        Assert.Equal("Ankara", flight.RouteAirportName);
        Assert.Equal("Türkiye", flight.RouteCountryName);
        Assert.Equal("Turkish Airlines", flight.AirlineName);
        Assert.Equal(1, f.Api.Logins); // the reference load shares the board's session
        Assert.Equal(9, f.Api.MetadataRequests); // loaded once per tenant, not per flight type
    }

    [Fact]
    public async Task Loaded_flights_carry_their_code_shares_after_the_operating_designator()
    {
        var f = await Loaded(Arrival(100) with { ArrivalCodeShares = [new MergedCodeShare("LH", "900")] });

        Assert.Equal(
            [new FidsFlightDesignator("TK", "100", "Turkish Airlines"), new FidsFlightDesignator("LH", "900")],
            Assert.Single(f.Store.GetAll(_tenantId)).Designators);
    }

    [Fact]
    public async Task A_board_still_loads_with_codes_when_the_reference_data_cannot_be_read()
    {
        var f = new Fixture();
        f.Api.FailMetadata = true;

        await f.Bootstrapper.EnsureBootstrappedAsync(_tenantId, FlightTypes.Arrival, TestContext.Current.CancellationToken);

        var flight = Assert.Single(f.Store.GetAll(_tenantId));
        Assert.Equal("ESB", flight.RouteAirportCode);
        Assert.Null(flight.RouteAirportName);
        Assert.False(f.Reference.IsLoaded(_tenantId));
    }

    [Fact]
    public async Task A_second_call_does_not_log_in_or_load_again()
    {
        var f = new Fixture();

        await f.Bootstrapper.EnsureBootstrappedAsync(_tenantId, FlightTypes.Arrival, TestContext.Current.CancellationToken);
        await f.Bootstrapper.EnsureBootstrappedAsync(_tenantId, FlightTypes.Arrival, TestContext.Current.CancellationToken);
        await f.Bootstrapper.EnsureBootstrappedAsync(_tenantId, FlightTypes.Departure, TestContext.Current.CancellationToken);

        Assert.Equal(1, f.Api.Logins); // one session per tenant, shared by both flight types
        Assert.Equal(2, f.Api.FlightRequests); // one load per flight type
    }

    [Fact]
    public async Task Concurrent_callers_share_one_login_and_one_load()
    {
        var f = new Fixture();

        await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => f.Bootstrapper.EnsureBootstrappedAsync(_tenantId, FlightTypes.Arrival, default)));

        Assert.Equal(1, f.Api.Logins);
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
    public async Task The_load_asks_for_the_tenant_local_date_and_no_status_filter()
    {
        var f = new Fixture();
        f.Api.TimeZone = "Europe/Istanbul";
        f.Clock.Advance(TimeSpan.FromHours(9.5)); // 21:30 UTC on 2 Dec = 00:30 on 3 Dec in Istanbul

        await f.Bootstrapper.EnsureBootstrappedAsync(_tenantId, FlightTypes.Arrival, TestContext.Current.CancellationToken);

        var url = Assert.Single(f.Api.FlightUrls);
        Assert.Contains("fromDate=2026-12-02&toDate=2026-12-04", url);
        Assert.DoesNotContain("statuses=", url);
        Assert.Equal("Europe/Istanbul", f.Zones.Get(_tenantId));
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

        Assert.Equal(1, f.Api.Logins);
        Assert.Equal(1, f.Api.FlightRequests);
        Assert.Single(f.Store.GetAll(_tenantId));
    }

    private static MergedFlightRow Arrival(long id, string? gates = "A1", string? number = "100") => new(
        id, null, $"TK{number}", "TK", number, null, null, new DateOnly(2026, 12, 2), "SKD", null,
        _now, null, null, null, null, "ESB", null, gates, null, null, null, null, null, null, null, null, null);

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
        Assert.Equal(18, f.Api.MetadataRequests); // the reference data was read again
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

        Assert.Equal(["TK100", "LH900"], Codes());

        f.Api.Rows = type => type == FlightTypes.Arrival ? [Arrival(100)] : [];

        await Reload(f);

        Assert.Equal(["TK100"], Codes());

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

        Assert.Contains("fromDate=2026-12-01", Assert.Single(f.Api.FlightUrls));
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

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_failed_reload_keeps_the_board_and_says_why(bool loginFails)
    {
        var f = await Loaded(Arrival(100));
        f.Api.FailFlights = !loginFails;
        f.Api.FailLogins = loginFails;
        if (loginFails)
            f.Clock.Advance(TimeSpan.FromHours(23.99)); // the session is about to expire, so the reload has to log in

        var result = await Reload(f);

        Assert.NotNull(result.Error);
        Assert.Null(result.Arrivals);
        Assert.True(f.Store.TryGetExisting(_tenantId, FlightTypes.Arrival, 100, out _));
    }

    private sealed class FakeFlightApi : HttpMessageHandler
    {
        private int _logins;
        private int _flightRequests;
        private int _metadataRequests;
        private readonly List<string> _urls = [];

        public bool FailLogins { get; set; }
        public bool FailFlights { get; set; }
        public bool FailMetadata { get; set; }
        // What the flight list answers for each direction; one flight (100, at gate A1) unless a test sets its own.
        public Func<string, IReadOnlyList<MergedFlightRow>>? Rows { get; set; }
        public Action? WhileLoading { get; set; }
        public string TimeZone { get; set; } = "UTC";
        public TaskCompletionSource? Gate { get; set; }
        public int Logins => _logins;
        public int FlightRequests => _flightRequests;
        public int MetadataRequests => _metadataRequests;
        public IReadOnlyList<string> FlightUrls { get { lock (_urls) return [.. _urls]; } }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var path = request.RequestUri!.PathAndQuery;
            if (request.Method == HttpMethod.Post && path.EndsWith("/api/auth/client-token", StringComparison.Ordinal))
            {
                Interlocked.Increment(ref _logins);
                if (FailLogins)
                    return new HttpResponseMessage(HttpStatusCode.InternalServerError);

                var token = new ClientTokenResponse("token", _now.AddDays(1), TimeZone);
                return Json(new { Data = token });
            }

            if (path.Contains("/api/metadata/", StringComparison.Ordinal))
            {
                Interlocked.Increment(ref _metadataRequests);
                if (FailMetadata)
                    return new HttpResponseMessage(HttpStatusCode.InternalServerError);

                object[] data = path[(path.LastIndexOf('/') + 1)..] switch
                {
                    "airports" => [new { Code = "ESB", IataCode = "ESB", IcaoCode = "LTAC", Name = "Esenboga", DisplayName = "Ankara", CountryCode = "TR" }],
                    "airlines" => [new { Code = "TK", IataCode = "TK", IcaoCode = "THY", Name = "TURKISH AIRLINES", DisplayName = "Turkish Airlines" }],
                    "countries" => [new { Code = "TR", Name = "Türkiye" }],
                    _ => [],
                };
                return Json(new { Data = data });
            }

            Interlocked.Increment(ref _flightRequests);
            lock (_urls) _urls.Add(path);
            if (Gate is { } gate)
                await gate.Task.WaitAsync(ct);
            if (FailFlights)
                return new HttpResponseMessage(HttpStatusCode.InternalServerError);

            WhileLoading?.Invoke();
            var direction = path.Contains("direction=Arrival", StringComparison.Ordinal) ? FlightTypes.Arrival : FlightTypes.Departure;
            var rows = Rows?.Invoke(direction) ?? [Arrival(100)];
            return Json(new { Data = rows, Pagination = new { Page = 1, PageSize = 1000, TotalCount = rows.Count, TotalPages = 1 } });
        }

        private static HttpResponseMessage Json(object body) => new(HttpStatusCode.OK) { Content = JsonContent.Create(body) };
    }

    private sealed class FakeHttpClients(HttpMessageHandler handler) : IFlightApiHttpClients
    {
        public HttpClient Create() => new(handler, disposeHandler: false) { BaseAddress = new Uri("http://flight-api") };
    }

    private sealed class FakeStatusMappings : IStatusMappingRegistry
    {
        private static readonly StatusMapper _mapper = StatusMapper.Build(
            [StatusMapping.Create(StatusMappingDimensions.Flight, null, "SKD", InternalFlightStatuses.Scheduled)]);

        public Task<StatusMapper> GetMapperAsync(string tenantId, CancellationToken ct) => Task.FromResult(_mapper);

        public void Invalidate(string tenantId) { }
    }
}
