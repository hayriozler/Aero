using Aero.Fids.Application.ReferenceData;
using Aero.Fids.Application.Statuses;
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
            var http = httpFactory.Create();
            var count = 0;
            var page = 1;

            while (true)
            {
                // The window matches FlightBoardStore.IsOnBoard (today and tomorrow in the tenant time zone). No status filter:
                // the live path takes every status, and a restart must not lose boarding or delayed flights.
                var url = $"/{tenantId}/api/flights?fromDate={today:yyyy-MM-dd}&toDate={today.AddDays(1):yyyy-MM-dd}" +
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
                    var flight = ToFidsFlight(row, flightType, session.TimeZone, statusMapper);
                    if (flight is not null)
                        store.ApplyIfAbsent(tenantId, reference.Enrich(flight));
                }
                count += rows.Count;

                var pagination = envelope?.Pagination;
                if (pagination is null || page * pagination.PageSize >= pagination.TotalCount || rows.Count == 0)
                    break;
                page++;
            }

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

    private static FidsFlight? ToFidsFlight(MergedFlightRow row, string flightType, string tenantTimeZone, StatusMapper statusMapper)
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
                .. Split(isArrival ? row.ArrivalGates : row.DepartureGates).Select(code => new FidsResource(ResourceKinds.Gate, code, null, null)),
                    .. Split(isArrival ? row.ArrivalBaggageBelts : null).Select(code => new FidsResource(ResourceKinds.Belt, code, null, null)),
                    .. Split(!isArrival ? row.DepartureCounters : null).Select(code => new FidsResource(ResourceKinds.Counter, code, null, null)),
                    .. Split(isArrival ? row.ArrivalParkPositions : row.DepartureParkPositions).Select(code => new FidsResource(ResourceKinds.Spot, code, null, null)),
            ],
            RouteViaAirportCode: isArrival ? row.PreviousAirportCode : row.NextAirportCode);
    }

    private static string QueryString(string key, IReadOnlyList<string> values) =>
        string.Join('&', values.Select(v => $"{key}={Uri.EscapeDataString(v)}"));

    private static string[] Split(string? value) => (value ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

}
