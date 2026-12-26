using Aero.Fids.Application.Datasets;
using Aero.Fids.Application.ReferenceData;
using Aero.Fids.Application.Statuses;
using Aero.Fids.Domain.Boards;
using Aero.Fids.Domain.Flights;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Domain;
using Microsoft.Extensions.Logging;
using System.Collections.Concurrent;

namespace Aero.Fids.Application.Flights;

/// <summary>
/// Loads the boards of a tenant by asking Flight for the flights dataset: one request per direction, covering yesterday to tomorrow in the
/// tenant's time zone. Register it as a singleton: the bootstrap caches live in the instance, so every screen connection shares one load per
/// tenant and flight type. The load runs on the instance's own lifetime token (cancelled on dispose, not by the first caller); callers only
/// stop waiting when their token is cancelled.
/// </summary>
public sealed class FlightBoardBootstrapper(
    IDatasetClient datasets, IReferenceDataStore referenceData, IFlightBoardStore store, IStatusMappingRegistry statusMappings,
    ITenantTimeZones timeZones, TimeProvider clock, ILogger<FlightBoardBootstrapper> logger)
    : IFlightBoardBootstrapper, IDisposable
{
    private static readonly TimeSpan _retryCooldown = TimeSpan.FromSeconds(10);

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

        // A failed load is not cached. Retry on the next call, but not on every call while Flight does not answer.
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
            var ct = _lifetime.Token;

            // Names first, so loaded flights carry them; the reply also tells the tenant's time zone. A failed reference load still lets the board load.
            await referenceData.EnsureLoadedAsync(tenantId, ct);
            var reference = referenceData.Get(tenantId);
            var (result, _) = await RequestFlightsAsync(tenantId, flightType, ct);
            if (result.Data is not { } rows)
            {
                logger.LogError(
                    "Flight did not give the {FlightType} flights of tenant {TenantId}: {Code}. {Reasons} It is retried on the next request and the board is fed by RabbitMQ deltas meanwhile.",
                    flightType, tenantId, result.Failure!.Code, string.Join("; ", result.Failure.Reasons));
                return false;
            }

            var statusMapper = await statusMappings.GetMapperAsync(tenantId, ct);
            var (count, _) = Convert(rows, flightType, timeZones.Get(tenantId), reference, statusMapper, flight => store.ApplyIfAbsent(tenantId, flight));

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

    // The window is the tenant's local yesterday to tomorrow. Until the time zone is known the window is made with UTC, and when the reply
    // tells a zone with another local date, the request is made once more with that date.
    private async Task<(DatasetResult<List<MergedFlightRow>> Result, DateOnly Today)> RequestFlightsAsync(
        string tenantId, string flightType, CancellationToken ct)
    {
        var today = TenantLocalTime.DateOf(clock.GetUtcNow(), timeZones.Get(tenantId));
        var result = await datasets.RequestFlightsAsync(tenantId, flightType, today, ct);
        if (result.Succeeded)
        {
            timeZones.Set(tenantId, result.TenantTimeZone);
            var local = TenantLocalTime.DateOf(clock.GetUtcNow(), timeZones.Get(tenantId));
            if (local != today)
            {
                today = local;
                result = await datasets.RequestFlightsAsync(tenantId, flightType, today, ct);
            }
        }

        return (result, today);
    }

    // Rows counts the flights of that direction, Incomplete those no board can show.
    private static (int Rows, int Incomplete) Convert(
        IEnumerable<MergedFlightRow> rows, string flightType, string tenantTimeZone, TenantReferenceData reference,
        StatusMapper statusMapper, Action<FidsFlight> onFlight)
    {
        var count = 0;
        var incomplete = 0;
        foreach (var row in rows)
        {
            if ((flightType == FlightTypes.Arrival ? row.ArrivalId : row.DepartureId) is null)
                continue;

            count++;
            if (ToFidsFlight(row, flightType, tenantTimeZone, statusMapper, reference) is { } flight)
                onFlight(reference.Enrich(flight));
            else
                incomplete++;
        }

        return (count, incomplete);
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

            // Tracking starts before the requests: what a live update touches while Flight answers is not overwritten by the answer.
            using var changes = store.TrackLiveChanges(tenantId);

            var metadataTask = referenceData.ReloadAsync(tenantId, ct);
            // The days of the window are the tenant's local days. The time zone comes with the reference data when FIDS does not know it yet.
            if (!timeZones.IsKnown(tenantId))
                await metadataTask;

            var arrivalsTask = RequestFlightsAsync(tenantId, FlightTypes.Arrival, ct);
            var departuresTask = RequestFlightsAsync(tenantId, FlightTypes.Departure, ct);
            var referenceResult = await metadataTask;
            referenceRefreshed = referenceResult.Loaded;
            var (arrivalsResult, today) = await arrivalsTask;
            var (departuresResult, _) = await departuresTask;

            var failure = arrivalsResult.Failure ?? departuresResult.Failure;
            if (failure is not null)
            {
                logger.LogWarning("Reload of the boards of tenant {TenantId} failed: {Code}. The boards stay as they were.", tenantId, failure.Code);
                return Failed(referenceRefreshed, failure);
            }

            var tenantTimeZone = timeZones.Get(tenantId);
            var reference = referenceData.Get(tenantId);
            var statusMapper = await statusMappings.GetMapperAsync(tenantId, ct);

            var flights = new List<FidsFlight>();
            var arrivals = Convert(arrivalsResult.Data!, FlightTypes.Arrival, tenantTimeZone, reference, statusMapper, flights.Add);
            var departures = Convert(departuresResult.Data!, FlightTypes.Departure, tenantTimeZone, reference, statusMapper, flights.Add);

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

        static BoardReloadResult Failed(bool referenceRefreshed, DatasetFailure failure) =>
            new(referenceRefreshed, failure.Message, ErrorCode: failure.Code, Reasons: failure.Reasons);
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
}
