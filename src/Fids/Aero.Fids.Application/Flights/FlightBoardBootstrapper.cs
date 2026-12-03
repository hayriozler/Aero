using Aero.Fids.Application.Statuses;
using Aero.Fids.Domain.Flights;
using Aero.Shared.Application.Managers;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Contracts.Responses;
using Aero.Shared.Contracts.Tenancy;
using Aero.Shared.Domain;
using Microsoft.Extensions.DependencyInjection;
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
    IFlightApiHttpClients httpFactory, IServiceScopeFactory scopes, IFlightBoardStore store, IStatusMappingRegistry statusMappings,
    ITenantTimeZones timeZones, TimeProvider clock, ILogger<FlightBoardBootstrapper> logger)
    : IFlightBoardBootstrapper, IDisposable
{
    private const string _clientId = ClientAppIds.Fids;
    private static readonly TimeSpan _tokenRefreshMargin = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan _retryCooldown = TimeSpan.FromSeconds(10);
    private static readonly string[] _wantedFlightTypeCodes = ["J"];
    private const int _pageSize = 1000;

    private readonly CancellationTokenSource _lifetime = new();
    private readonly ConcurrentDictionary<(string TenantId, string FlightType), Lazy<Task<bool>>> _bootstraps = new();
    private readonly ConcurrentDictionary<string, Lazy<Task<TenantSession?>>> _sessions = new(StringComparer.OrdinalIgnoreCase);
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
            var session = await GetSessionAsync(tenantId);
            if (session is null)
                return false;

            var ct = _lifetime.Token;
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
                        _sessions.TryRemove(tenantId, out _);
                    response.EnsureSuccessStatusCode();
                }

                var envelope = await response.Content.ReadFromJsonAsync<ApiEnvelope<List<MergedFlightRow>>>(cancellationToken: ct);
                var rows = envelope?.Data ?? [];
                foreach (var row in rows)
                {
                    var flight = ToFidsFlight(row, flightType, session.TimeZone, statusMapper);
                    if (flight is not null)
                        store.ApplyIfAbsent(tenantId, flight);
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

    private async Task<TenantSession?> GetSessionAsync(string tenantId)
    {
        while (true)
        {
            var lazy = _sessions.GetOrAdd(tenantId, static (id, self) => new Lazy<Task<TenantSession?>>(() => self.LoginAsync(id)), this);
            var session = await lazy.Value;
            if (session is null)
            {
                // A failed login is not cached either.
                _sessions.TryRemove(new KeyValuePair<string, Lazy<Task<TenantSession?>>>(tenantId, lazy));
                return null;
            }

            if (session.ExpiresAt - _tokenRefreshMargin > clock.GetUtcNow())
                return session;

            _sessions.TryRemove(new KeyValuePair<string, Lazy<Task<TenantSession?>>>(tenantId, lazy));
        }
    }

    private async Task<TenantSession?> LoginAsync(string tenantId)
    {
        var ct = _lifetime.Token;
        try
        {
            string? secret;
            using (var scope = scopes.CreateScope())
                secret = await scope.ServiceProvider.GetRequiredService<IClientAppManager>().GetSecretAsync(tenantId, _clientId, ct);

            if (secret is null)
            {
                logger.LogWarning("No '{ClientId}' ClientApp provisioned for tenant {TenantId}; board starts empty until RabbitMQ deltas arrive.", _clientId, tenantId);
                return null;
            }

            using var response = await httpFactory.Create().PostAsJsonAsync(
                $"/{tenantId}/api/auth/client-token", new { ClientId = _clientId, ClientSecret = secret }, ct);
            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync(ct);
                logger.LogError(
                    "client-token request for tenant {TenantId} returned {StatusCode}. Body: {Body}",
                    tenantId, (int)response.StatusCode, body);
                response.EnsureSuccessStatusCode();
            }

            var envelope = await response.Content.ReadFromJsonAsync<ApiEnvelope<ClientTokenResponse>>(cancellationToken: ct);
            if (envelope?.Data is not { } token)
            {
                logger.LogError("Client-token request for tenant {TenantId} returned no data.", tenantId);
                return null;
            }

            timeZones.Set(tenantId, token.TimeZone);
            return new TenantSession(token.Token, token.ExpiresAt, token.TimeZone);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogError(ex, "Failed to obtain a client-credentials token for tenant {TenantId}; board starts empty until RabbitMQ deltas arrive.", tenantId);
            return null;
        }
        catch (OperationCanceledException)
        {
            return null;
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
            [new FidsFlightDesignator(airlineCode, flightNumber)],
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
            ]);
    }

    private static string QueryString(string key, IReadOnlyList<string> values) =>
        string.Join('&', values.Select(v => $"{key}={Uri.EscapeDataString(v)}"));

    private static string[] Split(string? value) => (value ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private sealed record TenantSession(string Token, DateTimeOffset ExpiresAt, string TimeZone);

    private sealed record ApiEnvelope<T>(T? Data, ApiPagination? Pagination);

    private sealed record ApiPagination(int Page, int PageSize, int TotalCount, int TotalPages);
}
