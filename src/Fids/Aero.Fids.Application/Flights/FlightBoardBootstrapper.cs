using Aero.Fids.Application.ReferenceData;
using Aero.Fids.Application.Statuses;
using Aero.Fids.Domain.Boards;
using Aero.Fids.Domain.Flights;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Domain;
using Microsoft.Extensions.Logging;
using System.Collections.Concurrent;
using System.Net.Http.Headers;

namespace Aero.Fids.Application.Flights;

/// <summary>
/// Loads the initial board of a tenant from the Flight API. Register it as a singleton: the session and
/// bootstrap caches live in the instance, so every screen connection shares one login and one load per tenant and
/// flight type. The load runs on the instance's own lifetime token (cancelled on dispose, not by the first caller);
/// callers only stop waiting when their token is cancelled.
/// </summary>
public sealed class FlightBoardBootstrapper(
    IFlightApiHttpClients httpFactory, IFlightApiSessions sessions, IReferenceDataStore referenceData, IFlightBoardStore store,
    IStatusMappingRegistry statusMappings, TimeProvider clock, ILogger<FlightBoardBootstrapper> logger)
    : IFlightBoardBootstrapper, IDisposable
{
    private static readonly TimeSpan _retryCooldown = TimeSpan.FromSeconds(10);
    private static readonly string[] _wantedFlightTypeCodes = ["J"];
    private const int _pageSize = 1000;

    private readonly CancellationTokenSource _lifetime = new();
    private readonly ConcurrentDictionary<(string TenantId, string FlightType), Lazy<Task<bool>>> _bootstraps = new();
    private readonly ConcurrentDictionary<(string TenantId, string FlightType), DateTimeOffset> _failedAt = new();

    private readonly ConcurrentDictionary<string, Lazy<Task<BoardReloadResult>>> _reloads = new(StringComparer.OrdinalIgnoreCase);

    // Clicks while a reload of the tenant is running share it.
    public async Task<BoardReloadResult> ReloadAsync(string tenantId, CancellationToken ct)
    {
        var lazy = _reloads.GetOrAdd(tenantId, static (id, self) => new Lazy<Task<BoardReloadResult>>(() => self.ReloadBoardsAsync(id)), this);
        return await lazy.Value.WaitAsync(ct);
    }

    public async Task EnsureBootstrappedAsync(string tenantId, string flightType, CancellationToken ct)
    {
        var key = (tenantId, flightType);

        // A failed load is not cached. Retry on the next call, but not on every call while the API is down.
        if (!_bootstraps.ContainsKey(key) && _failedAt.TryGetValue(key, out var failedAt) && clock.GetUtcNow() - failedAt < _retryCooldown)
            return;

        var lazy = _bootstraps.GetOrAdd(key, static (k, self) =>
            new Lazy<Task<bool>>(() => self.LoadAsync(k.TenantId, k.FlightType)), this);

        if (!await lazy.Value.WaitAsync(ct))
        {
            _bootstraps.TryRemove(new KeyValuePair<(string, string), Lazy<Task<bool>>>(key, lazy));
            _failedAt[key] = clock.GetUtcNow();
        }
        else
        {
            _failedAt.TryRemove(key, out _);
        }
    }

    public void Dispose() => _lifetime.Cancel();

    private async Task<bool> LoadAsync(string tenantId, string flightType)
    {
        using var tenantScope = logger.BeginTenantScope(tenantId);
        try
        {
            var session = await sessions.GetAsync(tenantId);
            if (session is null)
                return false;

            var ct = _lifetime.Token;

            // Names first, so loaded flights carry them. A failed reference load still lets the board load.
            await referenceData.EnsureLoadedAsync(tenantId, ct);
            var reference = referenceData.Get(tenantId);
            var today = TenantLocalTime.DateOf(clock.GetUtcNow(), session.TimeZone);
            var statusMapper = await statusMappings.GetMapperAsync(tenantId, ct);
            var (count, _) = await FetchAsync(
                tenantId, flightType, session, today, reference, statusMapper,
                flight => store.ApplyIfAbsent(tenantId, flight), ct);

            logger.LogInformation("Bootstrapped {Count} {FlightType} flights for tenant {TenantId}.", count, flightType, tenantId);
            return true;
        }
        catch (Exception ex) when (!_lifetime.IsCancellationRequested)
        {
            logger.LogError(ex, "Failed to bootstrap {FlightType} board for tenant {TenantId}; it is retried on the next request and the board is fed by RabbitMQ deltas meanwhile.", flightType, tenantId);
            return false;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    // Reads every page of one direction. Rows counts the flights of that direction, Incomplete those no board can show.
    private async Task<(int Rows, int Incomplete)> FetchAsync(
        string tenantId, string flightType, FlightApiSession session, DateOnly today, TenantReferenceData reference,
        StatusMapper statusMapper, Action<FidsFlight> onFlight, CancellationToken ct)
    {
        var http = httpFactory.Create();
        var count = 0;
        var incomplete = 0;
        var page = 1;

        while (true)
        {
            // Yesterday too: a flight dated then can be timed today, and FlightBoardStore.IsOnBoard decides. No status filter:
            // the live path takes every status, and a restart must not lose boarding or delayed flights.
            var url = $"/{tenantId}/api/flights?fromDate={today.AddDays(-1):yyyy-MM-dd}&toDate={today.AddDays(1):yyyy-MM-dd}" +
                $"&direction={flightType}&{QueryString("flightType", _wantedFlightTypeCodes)}" +
                $"&page={page}&pageSize={_pageSize}";

            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", session.Token);
            using var response = await http.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync(ct);
                logger.LogError(
                    "GET {Url} returned {StatusCode}. WWW-Authenticate: {WwwAuthenticate}. Body: {Body}",
                    url, (int)response.StatusCode, response.Headers.WwwAuthenticate, body);
                if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
                    sessions.Invalidate(tenantId);
                response.EnsureSuccessStatusCode();
            }

            var envelope = await response.Content.ReadFromJsonAsync<FlightApiEnvelope<List<MergedFlightRow>>>(cancellationToken: ct);
            var rows = envelope?.Data ?? [];
            foreach (var row in rows)
            {
                if ((flightType == FlightTypes.Arrival ? row.ArrivalId : row.DepartureId) is null)
                    continue;

                count++;
                if (ToFidsFlight(row, flightType, session.TimeZone, statusMapper, reference) is { } flight)
                    onFlight(reference.Enrich(flight));
                else
                    incomplete++;
            }

            var pagination = envelope?.Pagination;
            if (pagination is null || page * pagination.PageSize >= pagination.TotalCount || rows.Count == 0)
                return (count, incomplete);
            page++;
        }
    }

    private async Task<BoardReloadResult> ReloadBoardsAsync(string tenantId)
    {
        using var tenantScope = logger.BeginTenantScope(tenantId);
        var referenceRefreshed = false;
        try
        {
            var ct = _lifetime.Token;
            string[] flightTypes = [FlightTypes.Arrival, FlightTypes.Departure];

            // A first load that is still running would add what it read earlier on top of the reload.
            foreach (var flightType in flightTypes)
            {
                if (_bootstraps.TryGetValue((tenantId, flightType), out var running))
                    await running.Value;
            }

            var session = await sessions.GetAsync(tenantId);
            if (session is null)
                return new(false, "Could not log in to the Flight API. See the FIDS log.");

            referenceRefreshed = await referenceData.ReloadAsync(tenantId, ct);
            var reference = referenceData.Get(tenantId);
            var today = TenantLocalTime.DateOf(clock.GetUtcNow(), session.TimeZone);
            var statusMapper = await statusMappings.GetMapperAsync(tenantId, ct);

            using var changes = store.TrackLiveChanges(tenantId);
            var flights = new List<FidsFlight>();
            var arrivals = await FetchAsync(tenantId, FlightTypes.Arrival, session, today, reference, statusMapper, flights.Add, ct);
            var departures = await FetchAsync(tenantId, FlightTypes.Departure, session, today, reference, statusMapper, flights.Add, ct);

            var merge = store.Merge(changes, flights, today.AddDays(-1), today.AddDays(1));
            // Flights that stayed as a live update left them get the new reference names too.
            store.Refresh(tenantId, reference.Enrich);
            foreach (var flightType in flightTypes)
            {
                _bootstraps[(tenantId, flightType)] = new Lazy<Task<bool>>(Task.FromResult(true));
                _failedAt.TryRemove((tenantId, flightType), out _);
            }

            BoardReloadCounts Counts(string flightType, (int Rows, int Incomplete) fetched) => new(
                fetched.Rows, store.GetBoard(tenantId, flightType).Count,
                merge.Settled.Count(f => f.FlightType == flightType), merge.OutsideWindow.Count(f => f.FlightType == flightType),
                fetched.Incomplete);

            var result = new BoardReloadResult(
                referenceRefreshed, null, today.AddDays(-1), today.AddDays(1),
                Counts(FlightTypes.Arrival, arrivals), Counts(FlightTypes.Departure, departures), merge.Previous);
            logger.LogInformation(
                "Reloaded the boards of tenant {TenantId}: arrivals {Arrivals}, departures {Departures}.",
                tenantId, result.Arrivals, result.Departures);
            return result;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to reload the boards of tenant {TenantId}; they stay as they were.", tenantId);
            return new(referenceRefreshed, ex.Message);
        }
        finally
        {
            // Here, not in the caller: a caller that stops waiting must not leave a finished reload to be handed out again.
            _reloads.TryRemove(tenantId, out _);
        }
    }

    private static FidsFlight? ToFidsFlight(
        MergedFlightRow row, string flightType, string tenantTimeZone, StatusMapper statusMapper, TenantReferenceData reference)
    {
        var isArrival = flightType == FlightTypes.Arrival;
        var id = isArrival ? row.ArrivalId : row.DepartureId;
        if (id is null)
            return null;

        var airlineCode = isArrival ? row.ArrivalAirlineCode : row.DepartureAirlineCode;
        var flightNumber = isArrival ? row.ArrivalFlightNumber : row.DepartureFlightNumber;
        if (airlineCode is null || flightNumber is null)
            return null;

        var status = isArrival ? row.ArrivalStatus : row.DepartureStatus;
        var scheduledTime = isArrival ? row.Sta : row.Std;
        var estimatedTime = isArrival ? row.Eta : row.Etd;
        var terminalCode = isArrival ? row.ArrivalTerminalCode : row.DepartureTerminalCode;
        var routeAirportCode = isArrival ? row.OriginAirportCode : row.DestinationAirportCode;

        IEnumerable<FidsResource> Resources(string kind, string displayType, string? codes) =>
            ResourceCodeList.Parse(codes, reference.ResourcesOf(displayType)).Select(code => new FidsResource(kind, code, null, null));

        return new FidsFlight(
            id.Value,
            flightType,
            [
                new FidsFlightDesignator(airlineCode, flightNumber),
                .. ((isArrival ? row.ArrivalCodeShares : row.DepartureCodeShares) ?? [])
                    .Select(c => new FidsFlightDesignator(c.AirlineCode, c.FlightNumber)),
            ],
            row.FlightDate,
            statusMapper.MapFlightStatus(status, flightType),
            scheduledTime ?? DateTimeOffset.UtcNow,
            TenantLocalTime.Format(scheduledTime ?? DateTimeOffset.UtcNow, tenantTimeZone),
            estimatedTime,
            TenantLocalTime.FormatOrNull(estimatedTime, tenantTimeZone),
            terminalCode,
            routeAirportCode ?? "",
            [
                .. Resources(ResourceKinds.Gate, DisplayClientTypes.Gate, isArrival ? row.ArrivalGates : row.DepartureGates),
                .. Resources(ResourceKinds.Belt, isArrival ? DisplayClientTypes.ArrivalBelt : DisplayClientTypes.DepartureBelt,
                    isArrival ? row.ArrivalBaggageBelts : row.DepartureBaggageBelts),
                .. Resources(ResourceKinds.Counter, DisplayClientTypes.Counter, isArrival ? null : row.DepartureCounters),
                .. Resources(ResourceKinds.Spot, DisplayClientTypes.Spot, isArrival ? row.ArrivalParkPositions : row.DepartureParkPositions),
            ],
            RouteViaAirportCode: isArrival ? row.PreviousAirportCode : row.NextAirportCode);
    }

    private static string QueryString(string key, IReadOnlyList<string> values) =>
        string.Join('&', values.Select(v => $"{key}={Uri.EscapeDataString(v)}"));
}
