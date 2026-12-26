using Aero.Fids.Application.Datasets;
using Aero.Fids.Domain.Boards;
using Aero.Fids.Domain.ReferenceData;
using Microsoft.Extensions.Logging;
using System.Collections.Concurrent;
using System.Text.Json;

namespace Aero.Fids.Application.ReferenceData;

public sealed record ReferenceLoadResult(bool Loaded, DatasetFailure? Failure);

/// <summary>
/// Airports, airlines, countries, terminals and resources per tenant, requested from Flight (the metadata dataset) at start-up and by the
/// "Request flight data" button, and kept current by the Flight metadata change messages. Register it as a singleton.
/// </summary>
public interface IReferenceDataStore
{
    /// <summary>Loads the tenant once. A failed load is retried on a later call, after a cooldown. Returns whether it is loaded.</summary>
    Task<bool> EnsureLoadedAsync(string tenantId, CancellationToken ct);

    /// <summary>Requests the tenant again from Flight and replaces what is held in one step. On a failure the old data stays and the result says why.</summary>
    Task<ReferenceLoadResult> ReloadAsync(string tenantId, CancellationToken ct);

    bool IsLoaded(string tenantId);

    IReadOnlyCollection<string> LoadedTenants { get; }

    /// <summary>The tenant's current snapshot; empty until loaded.</summary>
    TenantReferenceData Get(string tenantId);

    /// <summary>Applies one change message. Ignored for a tenant that is not loaded: its load reads the current data.</summary>
    bool Apply(string tenantId, string entity, string operation, string code, JsonElement? data);
}

public sealed class ReferenceDataStore(
    IDatasetClient datasets, ITenantTimeZones timeZones, TimeProvider clock, ILogger<ReferenceDataStore> logger)
    : IReferenceDataStore
{
    private static readonly TimeSpan _retryCooldown = TimeSpan.FromSeconds(30);

    private readonly ConcurrentDictionary<string, TenantReferenceData> _data = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, Lazy<Task<ReferenceLoadResult>>> _loads = new(StringComparer.OrdinalIgnoreCase);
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

        // The request outlives a caller that stops waiting: the next caller shares it.
        var lazy = _loads.GetOrAdd(tenantId, static (id, self) => new Lazy<Task<ReferenceLoadResult>>(() => self.LoadAsync(id)), this);
        var loaded = (await lazy.Value.WaitAsync(ct)).Loaded;
        _loads.TryRemove(new KeyValuePair<string, Lazy<Task<ReferenceLoadResult>>>(tenantId, lazy));
        if (loaded)
            _failedAt.TryRemove(tenantId, out _);
        else
            _failedAt[tenantId] = clock.GetUtcNow();
        return loaded;
    }

    public async Task<ReferenceLoadResult> ReloadAsync(string tenantId, CancellationToken ct)
    {
        var result = await LoadAsync(tenantId).WaitAsync(ct);
        if (result.Loaded)
            _failedAt.TryRemove(tenantId, out _);
        return result;
    }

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

    private async Task<ReferenceLoadResult> LoadAsync(string tenantId)
    {
        var result = await datasets.RequestMetadataAsync(tenantId, CancellationToken.None);
        if (result.Data is not { } reply)
        {
            var failure = result.Failure!;
            logger.LogError(
                "Could not load reference data for tenant {TenantId}: {Code}; screens show codes instead of names until it loads. {Reasons}",
                tenantId, failure.Code, string.Join("; ", failure.Reasons));
            return new(false, failure);
        }

        timeZones.Set(tenantId, result.TenantTimeZone);
        var airports = reply.Airports ?? [];
        var airlines = reply.Airlines ?? [];
        var countries = reply.Countries ?? [];
        var terminals = reply.Terminals ?? [];
        var resources = new Dictionary<string, IReadOnlyList<ResourceInfo>>(StringComparer.OrdinalIgnoreCase)
        {
            [DisplayClientTypes.Gate] = reply.Gates ?? [],
            [DisplayClientTypes.Counter] = reply.Counters ?? [],
            [DisplayClientTypes.ArrivalBelt] = reply.ArrivalBelts ?? [],
            [DisplayClientTypes.DepartureBelt] = reply.DepartureBelts ?? [],
            [DisplayClientTypes.Spot] = reply.ParkPositions ?? [],
        };

        // One swap: readers see the old snapshot or the new one.
        _data[tenantId] = new TenantReferenceData(airports, airlines, countries, terminals, resources);
        logger.LogInformation(
            "Loaded reference data for tenant {TenantId}: {Airports} airports, {Airlines} airlines, {Countries} countries, {Terminals} terminals, {Resources} resources.",
            tenantId, airports.Count, airlines.Count, countries.Count, terminals.Count, resources.Values.Sum(r => r.Count));
        return new(true, null);
    }
}
