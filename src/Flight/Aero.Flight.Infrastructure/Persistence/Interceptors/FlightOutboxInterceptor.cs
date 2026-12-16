using Aero.Flight.Contracts.Outbound;
using Aero.Flight.Contracts.Topology;
using Aero.Flight.Domain.Common;
using Aero.Flight.Domain.Messaging;
using Aero.Flight.Domain.Metadatas;
using Aero.Flight.Domain.Ops;
using Aero.Flight.Domain.Ops.Passengers;
using Aero.Flight.Domain.Ops.Resources;
using Aero.Shared.Domain;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Aero.Flight.Infrastructure.Persistence.Interceptors;


public sealed class FlightOutboxInterceptor(IHttpContextAccessor httpContextAccessor, TimeProvider clock, ISequenceKeyAllocator keyAllocator)
    : SaveChangesInterceptor
{
    private static readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web)
    {
        TypeInfoResolver = new DefaultJsonTypeInfoResolver().WithAddedModifier(ExcludeFlightBackMetadatas),
    };
    private static readonly HashSet<string> _excludedFromChanges = ["Id", "CreatedAt", "CreatedBy", "UpdatedAt", "UpdatedBy"];

    // Read once per scope (a request or a job run), which belongs to one tenant.
    private string? _tenantTimeZone;

    private static void ExcludeFlightBackMetadatas(JsonTypeInfo typeInfo)
    {
        if (typeInfo.Type != typeof(OpsFlightParkPosition))
            return;

        for (var i = typeInfo.Properties.Count - 1; i >= 0; i--)
        {
            if (typeInfo.Properties[i].Name is "arrivalFlight" or "departureFlight")
                typeInfo.Properties.RemoveAt(i);
        }
    }

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken ct = default)
    {
        if (eventData.Context is not null)
            await EmitAsync(eventData.Context, allowDbFallback: true, ct);

        return await base.SavingChangesAsync(eventData, result, ct);
    }

    private async Task EmitAsync(DbContext context, bool allowDbFallback, CancellationToken ct)
    {
        await AssignKeysAsync(context, ct);

        var now = clock.GetUtcNow();
        var groups = new Dictionary<(Type FlightType, long FlightId), FlightEventGroup>();

        FlightEventGroup GroupFor(Type flightType, long flightId)
        {
            var key = (flightType, flightId);
            if (!groups.TryGetValue(key, out var group))
                groups[key] = group = new FlightEventGroup();
            return group;
        }

        foreach (var entry in context.ChangeTracker.Entries())
        {
            if (entry.Entity is ArrivalFlight or DepartureFlight && entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            {
                var flight = (OpsFlight)entry.Entity;
                var group = GroupFor(flight.GetType(), flight.Id);
                group.IsNew = entry.State == EntityState.Added;
                group.IsDeleted = entry.State == EntityState.Deleted;
                group.Changes = entry.State == EntityState.Modified ? BuildChanges(entry) : [];
                group.Snapshot = BuildSnapshot(entry, flight);
            }
            else if (entry.Entity is ResourceBase resource && entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            {
                var (flightType, kind) = ResolveResourceKind(resource);
                if (flightType is null)
                    continue;

                GroupFor(flightType, resource.FlightId).Track(kind, entry, resource);
            }
            else if (entry.Entity is OpsFlightParkPosition parkPosition && entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            {
                if (parkPosition.ArrivalFlightId is { } arrivalFlightId)
                    GroupFor(typeof(ArrivalFlight), arrivalFlightId).TrackParkPosition(entry, parkPosition);
                if (parkPosition.DepartureFlightId is { } departureFlightId)
                    GroupFor(typeof(DepartureFlight), departureFlightId).TrackParkPosition(entry, parkPosition);
            }
            else if (entry.Entity is OpsCodeShare codeShare && entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            {
                // A new flight's code shares have no flight id yet; they are read from the flight itself.
                if (codeShare.FlightId > 0)
                    GroupFor(codeShare is OpsArrivalCodeShare ? typeof(ArrivalFlight) : typeof(DepartureFlight), codeShare.FlightId)
                        .CodeShares.Add((entry.State, codeShare));
            }
            else if (entry.Entity is OpsPassenger passenger && entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            {
                var flightType = passenger is OpsArrivalPassenger ? typeof(ArrivalFlight) : typeof(DepartureFlight);
                GroupFor(flightType, passenger.FlightId).Track(ResourceKind.Passengers, entry, passenger);
            }
        }

        if (groups.Count == 0)
            return;

        var changedBy = ResolveUser();
        _tenantTimeZone ??= await ResolveTenantTimeZoneAsync(context, ct);
        var tenantTimeZone = _tenantTimeZone;

        // Everything the events need from the database is read here for all flights at once, not per flight.
        var stored = StoredRows.Empty;
        if (allowDbFallback)
        {
            await LoadMissingSnapshotsAsync(context, groups, ct);
            stored = await StoredRows.LoadAsync(context, groups, ct);
        }

        await AddAirlineIataCodesAsync(context, groups, ct);

        foreach (var ((flightType, flightId), group) in groups)
        {
            if (group.Snapshot is null)
                continue;

            var isArrival = flightType == typeof(ArrivalFlight);
            var routingKey = (isArrival, group.IsNew, group.IsDeleted) switch
            {
                (true, _, true) => RoutingKeys.Outbound.FlightArrivalDeleted,
                (false, _, true) => RoutingKeys.Outbound.FlightDepartureDeleted,
                (true, true, _) => RoutingKeys.Outbound.FlightArrivalCreated,
                (true, false, _) => RoutingKeys.Outbound.FlightArrivalUpdated,
                (false, true, _) => RoutingKeys.Outbound.FlightDepartureCreated,
                (false, false, _) => RoutingKeys.Outbound.FlightDepartureUpdated,
            };

            if (!group.IsNew && !group.IsDeleted)
                group.Snapshot["codeShares"] = CodeSharesOf(CurrentCodeShares(stored, flightId, isArrival, group));

            if (allowDbFallback && !group.IsDeleted)
                PopulateCurrentResources(stored, flightType, flightId, isArrival, group);

            var flightJson = JsonSerializer.SerializeToElement(group.Snapshot, _jsonOptions);
            var changes = group.Changes;

            FlightChanged payload = isArrival
                ? new ArrivalFlightChanged(Guid.NewGuid(), routingKey, now, changedBy, tenantTimeZone, flightJson, changes,
                    group.GatesResources, group.BeltsResources, group.ParkPositionsResources, group.PassengersResources)
                : new DepartureFlightChanged(Guid.NewGuid(), routingKey, now, changedBy, tenantTimeZone, flightJson, changes,
                    group.GatesResources, group.BeltsResources, group.ParkPositionsResources, group.CountersResources, group.PassengersResources);

            context.Add(OutboxMessage.Create(ExchangeNames.Flights, routingKey, payload.GetType().Name,
                JsonSerializer.Serialize(payload, payload.GetType(), _jsonOptions), now));
        }
    }

    private async Task AssignKeysAsync(DbContext context, CancellationToken ct)
    {
        var added = context.ChangeTracker.Entries()
            .Where(e => e.State == EntityState.Added
                && e.Entity is OpsFlight or ResourceBase or OpsFlightParkPosition or OpsPassenger)
            .ToList();
        if (added.Count > 0)
            await keyAllocator.AssignAsync(context, added, ct);
    }


    private static void PopulateCurrentResources(StoredRows stored, Type flightType, long flightId, bool isArrival, FlightEventGroup group)
    {
        if (isArrival)
        {
            var gates = BuildCurrentEntities<OpsArrivalGate>(stored, flightId, group.Gates);
            var belts = BuildCurrentEntities<OpsArrivalBelt>(stored, flightId, group.Belts);
            group.GatesResources = group.ToResourceChanged(gates.After);
            group.BeltsResources = group.ToResourceChanged(belts.After);
            group.PassengersResources = group.ToResourceChanged(BuildCurrentEntities<OpsArrivalPassenger>(stored, flightId, group.Passengers).After);

            ApplyRollup(group, "gates", "gateStatusCode", "deboardingBegin", "deboardingEnd", gates);
            ApplyRollup(group, "belts", "beltStatusCode", "beltBegin", "beltEnd", belts);
        }
        else
        {
            var gates = BuildCurrentEntities<OpsDepartureGate>(stored, flightId, group.Gates);
            var belts = BuildCurrentEntities<OpsDepartureBelt>(stored, flightId, group.Belts);
            var counters = BuildCurrentEntities<OpsCounter>(stored, flightId, group.Counters);
            group.GatesResources = group.ToResourceChanged(gates.After);
            group.BeltsResources = group.ToResourceChanged(belts.After);
            group.CountersResources = group.ToResourceChanged(counters.After);
            group.PassengersResources = group.ToResourceChanged(BuildCurrentEntities<OpsDeparturePassenger>(stored, flightId, group.Passengers).After);

            ApplyRollup(group, "gates", "gateStatusCode", "gateBegin", "gateEnd", gates);
            ApplyRollup(group, "belts", "beltStatusCode", "beltBegin", "beltEnd", belts);
            ApplyRollup(group, "counters", "counterStatusCode", "counterBegin", "counterEnd", counters);
        }

        var parkPositions = stored.ParkPositions(flightType == typeof(ArrivalFlight), flightId);
        group.ParkPositionsResources = group.ToResourceChanged(MergeEntities(parkPositions, group.ParkPositions, r => r.Id));
    }

    // Every event carries all code shares: a receiver replaces what it knows about the flight with the event.
    private static IEnumerable<OpsCodeShare> CurrentCodeShares(StoredRows stored, long flightId, bool isArrival, FlightEventGroup group) =>
        isArrival
            ? BuildCurrentEntities<OpsArrivalCodeShare>(stored, flightId, group.CodeShares).After.Select(r => r.Entity)
            : BuildCurrentEntities<OpsDepartureCodeShare>(stored, flightId, group.CodeShares).After.Select(r => r.Entity);

    private static List<object> CodeSharesOf(IEnumerable<OpsCodeShare> codeShares) =>
        [.. codeShares.Select(c => new { c.AirlineCode, c.FlightNumber })];

    // The flight-level rollups (e.g. counterBegin) change when only a resource row changes, so report them as flight changes too.
    private static void ApplyRollup<TResource>(
        FlightEventGroup group, string codesKey, string statusKey, string beginKey, string endKey,
        (List<TResource> Before, List<(string Operation, TResource Entity)> After) rows)
        where TResource : ResourceBase
    {
        var snapshot = group.Snapshot!;
        var after = rows.After.Select(r => (ResourceBase)r.Entity).ToList();
        var before = rows.Before.Cast<ResourceBase>().ToList();

        Set(codesKey, ResourceRollup.Codes(before), ResourceRollup.Codes(after));
        Set(statusKey, ResourceRollup.StatusCode(before), ResourceRollup.StatusCode(after));
        Set(beginKey, ResourceRollup.Begin(before), ResourceRollup.Begin(after));
        Set(endKey, ResourceRollup.End(before), ResourceRollup.End(after));

        void Set(string key, object? oldValue, object? newValue)
        {
            snapshot[key] = newValue;
            if (!group.IsNew && !Equals(oldValue, newValue))
                group.Changes[key] = new ChangedField(oldValue, newValue);
        }
    }


    private static (List<TResource> Before, List<(string Operation, TResource Entity)> After) BuildCurrentEntities<TResource>(
        StoredRows stored, long flightId, List<(EntityState State, FlightResourceBase Entity)> tracked)
        where TResource : FlightResourceBase
    {
        var dbRows = stored.Rows<TResource>(flightId);
        var trackedTyped = tracked.Select(t => (t.State, Entity: (TResource)t.Entity)).ToList();
        return (dbRows, MergeEntities(dbRows, trackedTyped, r => r.Id));
    }

    private static List<(string Operation, TEntity Entity)> MergeEntities<TEntity>(
        List<TEntity> dbRows, List<(EntityState State, TEntity Entity)> tracked, Func<TEntity, long> idOf)
        where TEntity : notnull
    {
        var byId = dbRows.ToDictionary(idOf);
        var added = new List<TEntity>();
        var stateById = new Dictionary<long, EntityState>();

        foreach (var (state, entity) in tracked)
        {
            if (state == EntityState.Added)
            {
                added.Add(entity);
                continue;
            }

            var id = idOf(entity);
            stateById[id] = state;
            if (state == EntityState.Deleted)
                byId.Remove(id);
            else
                byId[id] = entity;
        }

        var result = new List<(string, TEntity)>();
        foreach (var r in byId.Values)
        {
            var id = idOf(r);
            var operation = stateById.TryGetValue(id, out var s) ? OperationOf(s) : "unchanged";
            result.Add((operation, r));
        }
        foreach (var r in added)
            result.Add(("inserted", r));

        return result;
    }

    private static string OperationOf(EntityState state) => state switch
    {
        EntityState.Added => "inserted",
        EntityState.Modified => "updated",
        _ => "deleted",
    };

    private static (Type? FlightType, ResourceKind Kind) ResolveResourceKind(ResourceBase resource) => resource switch
    {
        OpsArrivalGate => (typeof(ArrivalFlight), ResourceKind.Gates),
        OpsArrivalBelt => (typeof(ArrivalFlight), ResourceKind.Belts),
        OpsDepartureGate => (typeof(DepartureFlight), ResourceKind.Gates),
        OpsDepartureBelt => (typeof(DepartureFlight), ResourceKind.Belts),
        OpsCounter => (typeof(DepartureFlight), ResourceKind.Counters),
        _ => (null, default),
    };

    private static Dictionary<string, ChangedField> BuildChanges(EntityEntry entry)
    {
        var changes = new Dictionary<string, ChangedField>();

        foreach (var prop in entry.OriginalValues.Properties)
        {
            if (_excludedFromChanges.Contains(prop.Name)) continue;

            var oldValue = entry.OriginalValues[prop];
            var newValue = entry.CurrentValues[prop];
            if (Equals(oldValue, newValue)) continue;

            changes[JsonNamingPolicy.CamelCase.ConvertName(prop.Name)] = new ChangedField(oldValue, newValue);
        }

        return changes;
    }

    private static Dictionary<string, object?> BuildSnapshot(EntityEntry entry, OpsFlight flight)
    {
        var snapshot = SnapshotOf(entry);

        if (flight is ArrivalFlight arrival)
        {
            snapshot["codeShares"] = CodeSharesOf(arrival.CodeShares);
            snapshot["gates"] = arrival.Gates;
            snapshot["gateStatusCode"] = arrival.GateStatusCode;
            snapshot["deboardingBegin"] = arrival.DeboardingBegin;
            snapshot["deboardingEnd"] = arrival.DeboardingEnd;
            snapshot["belts"] = arrival.Belts;
            snapshot["beltStatusCode"] = arrival.BeltStatusCode;
            snapshot["beltBegin"] = arrival.BeltBegin;
            snapshot["beltEnd"] = arrival.BeltEnd;
        }
        else if (flight is DepartureFlight departure)
        {
            snapshot["codeShares"] = CodeSharesOf(departure.CodeShares);
            snapshot["gates"] = departure.Gates;
            snapshot["gateStatusCode"] = departure.GateStatusCode;
            snapshot["gateBegin"] = departure.GateBegin;
            snapshot["gateEnd"] = departure.GateEnd;
            snapshot["belts"] = departure.Belts;
            snapshot["beltStatusCode"] = departure.BeltStatusCode;
            snapshot["beltBegin"] = departure.BeltBegin;
            snapshot["beltEnd"] = departure.BeltEnd;
            snapshot["counters"] = departure.Counters;
            snapshot["counterStatusCode"] = departure.CounterStatusCode;
            snapshot["counterBegin"] = departure.CounterBegin;
            snapshot["counterEnd"] = departure.CounterEnd;
        }

        return snapshot;
    }

    private static Dictionary<string, object?> SnapshotOf(EntityEntry entry)
    {
        var values = entry.State == EntityState.Deleted ? entry.OriginalValues : entry.CurrentValues;
        return values.Properties.ToDictionary(p => JsonNamingPolicy.CamelCase.ConvertName(p.Name), p => values[p]);
    }


    // A flight that only had a child row changed is not in the change tracker: its snapshot comes from the database.
    private static async Task LoadMissingSnapshotsAsync(
        DbContext context, Dictionary<(Type FlightType, long FlightId), FlightEventGroup> groups, CancellationToken ct)
    {
        var arrivalIds = MissingSnapshotIds(groups, typeof(ArrivalFlight));
        if (arrivalIds.Count > 0)
        {
            var arrivals = await context.Set<ArrivalFlight>().AsNoTracking()
                .Where(x => arrivalIds.Contains(x.Id)).ToListAsync(ct);
            foreach (var flight in arrivals)
                groups[(typeof(ArrivalFlight), flight.Id)].Snapshot = BuildSnapshot(context.Entry(flight), flight);
        }

        var departureIds = MissingSnapshotIds(groups, typeof(DepartureFlight));
        if (departureIds.Count > 0)
        {
            var departures = await context.Set<DepartureFlight>().AsNoTracking()
                .Where(x => departureIds.Contains(x.Id)).ToListAsync(ct);
            foreach (var flight in departures)
                groups[(typeof(DepartureFlight), flight.Id)].Snapshot = BuildSnapshot(context.Entry(flight), flight);
        }
    }

    private static List<long> MissingSnapshotIds(Dictionary<(Type FlightType, long FlightId), FlightEventGroup> groups, Type flightType) =>
        [.. groups.Where(g => g.Key.FlightType == flightType && g.Value.Snapshot is null).Select(g => g.Key.FlightId)];

    // "airlineCode" is Aero Flight's own key of the airline (often the ICAO code). Receivers that work with baggage messages
    // need the IATA code, so the event carries both.
    private static async Task AddAirlineIataCodesAsync(
        DbContext context, Dictionary<(Type FlightType, long FlightId), FlightEventGroup> groups, CancellationToken ct)
    {
        var snapshots = groups.Values.Select(g => g.Snapshot).OfType<Dictionary<string, object?>>().ToList();
        var codes = snapshots.Select(s => s["airlineCode"]).OfType<string>().Distinct().ToList();
        if (codes.Count == 0)
            return;

        var iataCodes = (await context.Set<Airline>().AsNoTracking().Where(a => codes.Contains(a.Id))
                .Select(a => new { a.Id, a.IataCode }).ToListAsync(ct))
            .ToDictionary(a => a.Id, a => a.IataCode, StringComparer.OrdinalIgnoreCase);

        foreach (var snapshot in snapshots)
            if (snapshot["airlineCode"] is string code && iataCodes.TryGetValue(code, out var iata))
                snapshot["airlineIataCode"] = iata;
    }

    private string ResolveUser() =>
        httpContextAccessor.HttpContext?.User.FindFirstValue(ClaimTypes.Name)
        ?? httpContextAccessor.HttpContext?.User.FindFirstValue("unique_name")
        ?? "system";

    private static async Task<string> ResolveTenantTimeZoneAsync(DbContext context, CancellationToken ct) =>
        await context.Set<AeroConfiguration>()
            .Where(c => c.ConfigurationName == "Display.TimeZone")
            .Select(c => c.Value)
            .FirstOrDefaultAsync(ct) ?? "UTC";

    // The changed flights' child rows as stored before this save, read with one query per table.
    private sealed class StoredRows
    {
        public static readonly StoredRows Empty = new();

        private readonly Dictionary<Type, ILookup<long, FlightResourceBase>> _byType = [];
        private ILookup<long, OpsFlightParkPosition> _arrivalPositions = Array.Empty<OpsFlightParkPosition>().ToLookup(_ => 0L);
        private ILookup<long, OpsFlightParkPosition> _departurePositions = Array.Empty<OpsFlightParkPosition>().ToLookup(_ => 0L);

        public List<TResource> Rows<TResource>(long flightId) where TResource : FlightResourceBase =>
            _byType.TryGetValue(typeof(TResource), out var rows) ? [.. rows[flightId].Cast<TResource>()] : [];

        public List<OpsFlightParkPosition> ParkPositions(bool arrival, long flightId) =>
            [.. (arrival ? _arrivalPositions : _departurePositions)[flightId]];

        // A flight created in this save has no stored rows yet, and a deleted one's event carries no resources.
        public static async Task<StoredRows> LoadAsync(
            DbContext context, Dictionary<(Type FlightType, long FlightId), FlightEventGroup> groups, CancellationToken ct)
        {
            List<long> IdsOf(Type flightType) =>
                [.. groups.Where(g => g.Key.FlightType == flightType && g.Value.Snapshot is not null && !g.Value.IsNew && !g.Value.IsDeleted)
                    .Select(g => g.Key.FlightId)];

            var stored = new StoredRows();
            var arrivalIds = IdsOf(typeof(ArrivalFlight));
            if (arrivalIds.Count > 0)
            {
                await stored.LoadAsync<OpsArrivalGate>(context, arrivalIds, ct);
                await stored.LoadAsync<OpsArrivalBelt>(context, arrivalIds, ct);
                await stored.LoadAsync<OpsArrivalPassenger>(context, arrivalIds, ct);
                await stored.LoadAsync<OpsArrivalCodeShare>(context, arrivalIds, ct);
                stored._arrivalPositions = (await context.Set<OpsFlightParkPosition>().AsNoTracking()
                    .Where(p => p.ArrivalFlightId != null && arrivalIds.Contains(p.ArrivalFlightId.Value)).ToListAsync(ct))
                    .ToLookup(p => p.ArrivalFlightId ?? 0);
            }

            var departureIds = IdsOf(typeof(DepartureFlight));
            if (departureIds.Count > 0)
            {
                await stored.LoadAsync<OpsDepartureGate>(context, departureIds, ct);
                await stored.LoadAsync<OpsDepartureBelt>(context, departureIds, ct);
                await stored.LoadAsync<OpsCounter>(context, departureIds, ct);
                await stored.LoadAsync<OpsDeparturePassenger>(context, departureIds, ct);
                await stored.LoadAsync<OpsDepartureCodeShare>(context, departureIds, ct);
                stored._departurePositions = (await context.Set<OpsFlightParkPosition>().AsNoTracking()
                    .Where(p => p.DepartureFlightId != null && departureIds.Contains(p.DepartureFlightId.Value)).ToListAsync(ct))
                    .ToLookup(p => p.DepartureFlightId ?? 0);
            }

            return stored;
        }

        private async Task LoadAsync<TResource>(DbContext context, List<long> flightIds, CancellationToken ct) where TResource : FlightResourceBase =>
            _byType[typeof(TResource)] = (await context.Set<TResource>().AsNoTracking().Where(r => flightIds.Contains(r.FlightId)).ToListAsync(ct))
                .ToLookup(r => r.FlightId, r => (FlightResourceBase)r);
    }

    private enum ResourceKind { Gates, Belts, Counters, Passengers }

    private sealed class FlightEventGroup
    {
        public bool IsNew;
        public bool IsDeleted;
        public Dictionary<string, object?>? Snapshot;
        public Dictionary<string, ChangedField> Changes = [];
        public IReadOnlyList<ResourceChanged>? GatesResources;
        public IReadOnlyList<ResourceChanged>? BeltsResources;
        public IReadOnlyList<ResourceChanged>? CountersResources;
        public IReadOnlyList<ResourceChanged>? ParkPositionsResources;
        public IReadOnlyList<ResourceChanged>? PassengersResources;

        public List<(EntityState State, FlightResourceBase Entity)> Gates { get; } = [];
        public List<(EntityState State, FlightResourceBase Entity)> Belts { get; } = [];
        public List<(EntityState State, FlightResourceBase Entity)> Counters { get; } = [];
        public List<(EntityState State, FlightResourceBase Entity)> Passengers { get; } = [];
        public List<(EntityState State, OpsFlightParkPosition Entity)> ParkPositions { get; } = [];
        public List<(EntityState State, FlightResourceBase Entity)> CodeShares { get; } = [];

        private readonly Dictionary<object, Dictionary<string, ChangedField>> _rowChanges = [with(ReferenceEqualityComparer.Instance)];

        public void Track(ResourceKind kind, EntityEntry entry, FlightResourceBase entity)
        {
            var state = entry.State;
            if (state == EntityState.Modified)
                _rowChanges[entity] = BuildChanges(entry);
            var list = kind switch
            {
                ResourceKind.Gates => Gates,
                ResourceKind.Belts => Belts,
                ResourceKind.Counters => Counters,
                _ => Passengers,
            };
            list.Add((state, entity));
        }

        public void TrackParkPosition(EntityEntry entry, OpsFlightParkPosition entity)
        {
            if (entry.State == EntityState.Modified)
                _rowChanges[entity] = BuildChanges(entry);
            ParkPositions.Add((entry.State, entity));
        }

        public List<ResourceChanged> ToResourceChanged<TEntity>(List<(string Operation, TEntity Entity)> merged)
            where TEntity : notnull =>
            [.. merged.Select(m => new ResourceChanged(
                m.Operation,
                JsonSerializer.SerializeToElement(m.Entity, m.Entity.GetType(), _jsonOptions),
                _rowChanges.GetValueOrDefault(m.Entity)))];
    }
}
