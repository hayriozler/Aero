using Aero.Shared.Contracts.Responses;
using Aero.Shared.Contracts.Tenancy;
using Microsoft.Extensions.Logging;
using System.Collections.Concurrent;

namespace Aero.Fids.Application.Flights;

public sealed record FlightApiSession(string Token, DateTimeOffset ExpiresAt, string TimeZone);

public sealed record FlightApiEnvelope<T>(T? Data, FlightApiPagination? Pagination);

public sealed record FlightApiPagination(int Page, int PageSize, int TotalCount, int TotalPages);

/// <summary>
/// One client-credentials login to the Flight API per tenant, shared by everything in FIDS that calls it.
/// Register it as a singleton. A failed login is not cached; an expiring token is renewed before use.
/// </summary>
public interface IFlightApiSessions
{
    Task<FlightApiSession?> GetAsync(string tenantId);

    // Call after a 401 so the next call logs in again.
    void Invalidate(string tenantId);
}

public sealed class FlightApiSessions(
    IFlightApiHttpClients httpFactory, FlightApiClientSettings clientSettings, ITenantTimeZones timeZones, TimeProvider clock,
    ILogger<FlightApiSessions> logger) : IFlightApiSessions, IDisposable
{
    private const string _clientId = ClientAppIds.Fids;
    private static readonly TimeSpan _tokenRefreshMargin = TimeSpan.FromMinutes(2);

    private readonly CancellationTokenSource _lifetime = new();
    private readonly ConcurrentDictionary<string, Lazy<Task<FlightApiSession?>>> _sessions = new(StringComparer.OrdinalIgnoreCase);

    public async Task<FlightApiSession?> GetAsync(string tenantId)
    {
        while (true)
        {
            var lazy = _sessions.GetOrAdd(tenantId, static (id, self) => new Lazy<Task<FlightApiSession?>>(() => self.LoginAsync(id)), this);
            var session = await lazy.Value;
            if (session is null)
            {
                _sessions.TryRemove(new KeyValuePair<string, Lazy<Task<FlightApiSession?>>>(tenantId, lazy));
                return null;
            }

            if (session.ExpiresAt - _tokenRefreshMargin > clock.GetUtcNow())
                return session;

            _sessions.TryRemove(new KeyValuePair<string, Lazy<Task<FlightApiSession?>>>(tenantId, lazy));
        }
    }

    public void Invalidate(string tenantId) => _sessions.TryRemove(tenantId, out _);

    public void Dispose() => _lifetime.Cancel();

    private async Task<FlightApiSession?> LoginAsync(string tenantId)
    {
        var ct = _lifetime.Token;
        try
        {
            var secret = clientSettings.ClientSecret;
            if (string.IsNullOrWhiteSpace(secret))
            {
                logger.LogWarning("FlightApi:ClientSecret is not set, so the {ClientId} client cannot log in for tenant {TenantId}; boards start empty until RabbitMQ deltas arrive.", _clientId, tenantId);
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

            var envelope = await response.Content.ReadFromJsonAsync<FlightApiEnvelope<ClientTokenResponse>>(cancellationToken: ct);
            if (envelope?.Data is not { } token)
            {
                logger.LogError("Client-token request for tenant {TenantId} returned no data.", tenantId);
                return null;
            }

            timeZones.Set(tenantId, token.TimeZone);
            return new FlightApiSession(token.Token, token.ExpiresAt, token.TimeZone);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogError(ex, "Failed to obtain a client-credentials token for tenant {TenantId}; boards start empty until RabbitMQ deltas arrive.", tenantId);
            return null;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }
}
