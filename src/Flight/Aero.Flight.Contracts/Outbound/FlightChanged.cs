using System.Text.Json;

namespace Aero.Flight.Contracts.Outbound;

public sealed record ChangedField(object? Old, object? New);

public sealed record ResourceChanged(string Operation, JsonElement Resource, IReadOnlyDictionary<string, ChangedField>? Changes = null);

public abstract record FlightChanged(
    Guid EventId,
    string EventType,
    string FlightType,
    DateTimeOffset OccurredAt,
    string ChangedBy,
    string TenantTimeZone,
    JsonElement Flight,
    IReadOnlyDictionary<string, ChangedField> Changes,
    IReadOnlyList<ResourceChanged>? GatesResources = null,
    IReadOnlyList<ResourceChanged>? BeltsResources = null,
    IReadOnlyList<ResourceChanged>? ParkPositionsResources = null,
    IReadOnlyList<ResourceChanged>? RoutingsResources = null,
    IReadOnlyList<ResourceChanged>? PassengersResources = null);

public sealed record ArrivalFlightChanged(
    Guid EventId,
    string EventType,
    DateTimeOffset OccurredAt,
    string ChangedBy,
    string TenantTimeZone,
    JsonElement Flight,
    IReadOnlyDictionary<string, ChangedField> Changes,
    IReadOnlyList<ResourceChanged>? GatesResources = null,
    IReadOnlyList<ResourceChanged>? BeltsResources = null,
    IReadOnlyList<ResourceChanged>? ParkPositionsResources = null,
    IReadOnlyList<ResourceChanged>? RoutingsResources = null,
    IReadOnlyList<ResourceChanged>? PassengersResources = null)
    : FlightChanged(EventId, EventType, "Arrival", OccurredAt, ChangedBy, TenantTimeZone, Flight, Changes, GatesResources, BeltsResources, ParkPositionsResources, RoutingsResources, PassengersResources);

public sealed record DepartureFlightChanged(
    Guid EventId,
    string EventType,
    DateTimeOffset OccurredAt,
    string ChangedBy,
    string TenantTimeZone,
    JsonElement Flight,
    IReadOnlyDictionary<string, ChangedField> Changes,
    IReadOnlyList<ResourceChanged>? GatesResources = null,
    IReadOnlyList<ResourceChanged>? BeltsResources = null,
    IReadOnlyList<ResourceChanged>? ParkPositionsResources = null,
    IReadOnlyList<ResourceChanged>? RoutingsResources = null,
    IReadOnlyList<ResourceChanged>? CountersResources = null,
    IReadOnlyList<ResourceChanged>? PassengersResources = null)
    : FlightChanged(EventId, EventType, "Departure", OccurredAt, ChangedBy, TenantTimeZone, Flight, Changes, GatesResources, BeltsResources, ParkPositionsResources, RoutingsResources, PassengersResources);
