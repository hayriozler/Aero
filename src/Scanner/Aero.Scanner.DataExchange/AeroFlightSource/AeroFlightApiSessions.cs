using System.Collections.Concurrent;
using Aero.Shared.Contracts.Tenancy;

namespace Aero.Scanner.DataExchange.AeroFlightSource;

internal sealed record AeroFlightClientSettings(string? ClientSecret);

internal sealed record AeroFlightSession(string Token, DateTimeOffset ExpiresAt, string TimeZone);

internal sealed record AeroFlightEnvelope<T>(T? Data, AeroFlightPagination? Pagination);

internal sealed record AeroFlightPagination(int Page, int PageSize, int TotalCount, int TotalPages);

// One client-credentials login to the Flight API per tenant (the Aero.Scanner client app), renewed before it expires.
internal sealed class AeroFlightApiSessions(
    IHttpClientFactory httpFactory, AeroFlightClientSettings settings, TimeProvider clock, ILogger<AeroFlightApiSessions> logger)
{
    public const string HttpClientName = "flight-api";
    private static readonly TimeSpan _refreshMargin = TimeSpan.FromMinutes(2);
    private readonly ConcurrentDictionary<string, AeroFlightSession> _sessions = new(StringComparer.OrdinalIgnoreCase);

    public async Task<AeroFlightSession?> GetAsync(string tenantId, CancellationToken ct)
    {
        if (_sessions.TryGetValue(tenantId, out var cached) && cached.ExpiresAt - _refreshMargin > clock.GetUtcNow())
            return cached;

        if (string.IsNullOrWhiteSpace(settings.ClientSecret))
        {
            logger.LogWarning("FlightApi:ClientSecret is not set, so the Scanner cannot read flights from Aero Flight for tenant {TenantId}.", tenantId);
            return null;
        }

        try
        {
            using var response = await httpFactory.CreateClient(HttpClientName).PostAsJsonAsync(
                $"/{tenantId}/api/auth/client-token", new { ClientId = ClientAppIds.Scanner, ClientSecret = settings.ClientSecret }, ct);
            response.EnsureSuccessStatusCode();
            var envelope = await response.Content.ReadFromJsonAsync<AeroFlightEnvelope<ClientTokenData>>(cancellationToken: ct);
            if (envelope?.Data is not { } token)
                return null;

            var session = new AeroFlightSession(token.Token, token.ExpiresAt, token.TimeZone);
            _sessions[tenantId] = session;
            return session;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogError(ex, "Could not log in to the Flight API for tenant {TenantId}.", tenantId);
            return null;
        }
    }

    public void Invalidate(string tenantId) => _sessions.TryRemove(tenantId, out _);

    private sealed record ClientTokenData(string Token, DateTimeOffset ExpiresAt, string TimeZone);
}
