using Aero.Fids.Application.Flights;
using Aero.Fids.Domain.Boards;
using Aero.Fids.Domain.ReferenceData;
using Microsoft.Extensions.Logging;
using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Text.Json;

namespace Aero.Fids.Application.ReferenceData;

/// <summary>
/// Airports, airlines, countries, terminals and resources per tenant, read from the Flight API and kept current
/// by the Flight metadata change messages. Register it as a singleton.
/// </summary>
public interface IReferenceDataStore
{
    /// <summary>Loads the tenant once. A failed load is retried on a later call, after a cooldown. Returns whether it is loaded.</summary>
    Task<bool> EnsureLoadedAsync(string tenantId, CancellationToken ct);

    /// <summary>Loads the tenant again from the Flight API and replaces what is held. Returns false when the load failed.</summary>
    Task<bool> ReloadAsync(string tenantId, CancellationToken ct);

    bool IsLoaded(string tenantId);

    IReadOnlyCollection<string> LoadedTenants { get; }

    /// <summary>The tenant's current snapshot; empty until loaded.</summary>
    TenantReferenceData Get(string tenantId);

    /// <summary>Applies one change message. Ignored for a tenant that is not loaded: its load reads the current data.</summary>
    bool Apply(string tenantId, string entity, string operation, string code, JsonElement? data);
}

public sealed class ReferenceDataStore(
    IFlightApiHttpClients httpFactory, IFlightApiSessions sessions, TimeProvider clock, ILogger<ReferenceDataStore> logger)
    : IReferenceDataStore, IDisposable
{
    private static readonly TimeSpan _retryCooldown = TimeSpan.FromSeconds(30);

    private readonly CancellationTokenSource _lifetime = new();
    private readonly ConcurrentDictionary<string, TenantReferenceData> _data = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, Lazy<Task<bool>>> _loads = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, DateTimeOffset> _failedAt = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyCollection<string> LoadedTenants => [.. _data.Keys];

    public bool IsLoaded(string tenantId) => _data.ContainsKey(tenantId);

    public TenantReferenceData Get(string tenantId) => _data.GetValueOrDefault(tenantId) ?? TenantReferenceData.Empty;

    public async Task<bool> EnsureLoadedAsync(string tenantId, CancellationToken ct)
    {
        if (IsLoaded(tenantId))
            return true;

        if (!_loads.ContainsKey(tenantId) && _failedAt.TryGetValue(tenantId, out var failedAt) && clock.GetUtcNow() - failedAt < _retryCooldown)
            return false;

        var lazy = _loads.GetOrAdd(tenantId, static (id, self) => new Lazy<Task<bool>>(() => self.LoadAsync(id)), this);
        var loaded = await lazy.Value.WaitAsync(ct);
        _loads.TryRemove(new KeyValuePair<string, Lazy<Task<bool>>>(tenantId, lazy));
        if (loaded)
            _failedAt.TryRemove(tenantId, out _);
        else
            _failedAt[tenantId] = clock.GetUtcNow();
        return loaded;
    }

    public Task<bool> ReloadAsync(string tenantId, CancellationToken ct) => LoadAsync(tenantId).WaitAsync(ct);

    public bool Apply(string tenantId, string entity, string operation, string code, JsonElement? data)
    {
        while (_data.TryGetValue(tenantId, out var current))
        {
            var next = current.With(entity, operation, code, data);
            if (ReferenceEquals(next, current))
                return false;
            if (_data.TryUpdate(tenantId, next, current))
                return true;
        }

        return false;
    }

    public void Dispose() => _lifetime.Cancel();

    private async Task<bool> LoadAsync(string tenantId)
    {
        var ct = _lifetime.Token;
        try
        {
            var session = await sessions.GetAsync(tenantId);
            if (session is null)
                return false;

            var http = httpFactory.Create();
            var airports = await GetListAsync<AirportInfo>(http, tenantId, session, "airports", ct);
            var airlines = await GetListAsync<AirlineInfo>(http, tenantId, session, "airlines", ct);
            var countries = await GetListAsync<CountryInfo>(http, tenantId, session, "countries", ct);
            var terminals = await GetListAsync<TerminalInfo>(http, tenantId, session, "terminals", ct);
            var resources = new Dictionary<string, IReadOnlyList<ResourceInfo>>(StringComparer.OrdinalIgnoreCase)
            {
                [DisplayClientTypes.Gate] = await GetListAsync<ResourceInfo>(http, tenantId, session, "gates", ct),
                [DisplayClientTypes.Counter] = await GetListAsync<ResourceInfo>(http, tenantId, session, "counters", ct),
                [DisplayClientTypes.ArrivalBelt] = await GetListAsync<ResourceInfo>(http, tenantId, session, "arrivalbelts", ct),
                [DisplayClientTypes.DepartureBelt] = await GetListAsync<ResourceInfo>(http, tenantId, session, "departurebelts", ct),
                [DisplayClientTypes.Spot] = await GetListAsync<ResourceInfo>(http, tenantId, session, "parkpositions", ct),
            };

            _data[tenantId] = new TenantReferenceData(airports, airlines, countries, terminals, resources);
            logger.LogInformation(
                "Loaded reference data for tenant {TenantId}: {Airports} airports, {Airlines} airlines, {Countries} countries, {Terminals} terminals, {Resources} resources.",
                tenantId, airports.Count, airlines.Count, countries.Count, terminals.Count, resources.Values.Sum(r => r.Count));
            return true;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogError(ex, "Failed to load reference data for tenant {TenantId}; screens show codes instead of names until it loads.", tenantId);
            return false;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    private async Task<IReadOnlyList<T>> GetListAsync<T>(HttpClient http, string tenantId, FlightApiSession session, string path, CancellationToken ct)
    {
        var url = $"/{tenantId}/api/metadata/{path}";
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", session.Token);
        using var response = await http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            logger.LogError("GET {Url} returned {StatusCode}.", url, (int)response.StatusCode);
            if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
                sessions.Invalidate(tenantId);
            response.EnsureSuccessStatusCode();
        }

        var envelope = await response.Content.ReadFromJsonAsync<FlightApiEnvelope<List<T>>>(cancellationToken: ct);
        return envelope?.Data ?? [];
    }
}
