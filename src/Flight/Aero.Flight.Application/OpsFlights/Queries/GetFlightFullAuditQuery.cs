using Aero.Flight.Application.Interfaces;
using Aero.Flight.Domain.Audit.Ops;
using Aero.Flight.Domain.Audit.Ops.Resources;
using Aero.Shared.Application;
using Aero.Shared.Contracts.Responses;
using Aero.Shared.Domain;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace Aero.Flight.Application.OpsFlights.Queries;

public sealed record GetFlightFullAuditQuery(long FlightId, bool IsArrival);

// A flight's Gate/Belt/Counter allocations are separate entities with their own audit log tables,
// keyed by the resource's own Id — not the flight's — so the flight's own audit query never sees
// them. This merges the flight's audit trail with its resources' audit trails (label-prefixed so
// the source is clear), sorted together. Resource audit rows carry their own FlightId (set by
// AuditInterceptor), so this works even for a resource that has since been deleted — no dependency
// on the resource still existing in its live table.
public sealed class GetFlightFullAuditQueryHandler(IFlightDbContext db) : IQueryHandler<GetFlightFullAuditQuery, IReadOnlyList<AuditEntryResponse>>
{
    public async Task<IReadOnlyList<AuditEntryResponse>> HandleAsync(GetFlightFullAuditQuery query, CancellationToken ct)
    {
        var flightKey = JsonSerializer.Serialize(new Dictionary<string, object?> { ["Id"] = query.FlightId });
        var entries = new List<AuditEntryResponse>();

        if (query.IsArrival)
        {
            entries.AddRange(await LoadFlightAsync<ArrivalFlightAudit>(flightKey, ct));
            entries.AddRange(await LoadResourceAsync<OpsArrivalGateAudit>("Gate", query.FlightId, ct));
            entries.AddRange(await LoadResourceAsync<OpsArrivalBeltAudit>("Belt", query.FlightId, ct));
        }
        else
        {
            entries.AddRange(await LoadFlightAsync<DepartureFlightAudit>(flightKey, ct));
            entries.AddRange(await LoadResourceAsync<OpsDepartureGateAudit>("Gate", query.FlightId, ct));
            entries.AddRange(await LoadResourceAsync<OpsDepartureBeltAudit>("Belt", query.FlightId, ct));
            entries.AddRange(await LoadResourceAsync<OpsCounterAudit>("Counter", query.FlightId, ct));
        }

        entries.AddRange(await LoadResourceAsync<OpsFlightParkPositionAudit>("Park Position", query.FlightId, ct));

        return [.. entries.OrderByDescending(e => e.Timestamp)];
    }

    private async Task<List<AuditEntryResponse>> LoadFlightAsync<TLog>(string flightPrimaryKeyJson, CancellationToken ct)
        where TLog : AuditLogBase
    {
        var logs = await db.Query<TLog>().Where(l => l.PrimaryKey == flightPrimaryKeyJson).ToListAsync(ct);
        return [.. logs.Select(l => new AuditEntryResponse(l.Id, l.Action, l.CreatedBy, l.Timestamp, l.Snapshot))];
    }

    private async Task<List<AuditEntryResponse>> LoadResourceAsync<TLog>(string label, long flightId, CancellationToken ct)
        where TLog : AuditLogBase, IFlightResourceAudit
    {
        var logs = await db.Query<TLog>().Where(l => l.FlightId == flightId).ToListAsync(ct);
        return [.. logs.Select(l => new AuditEntryResponse(l.Id, $"{ResourceLabel(label, l.ResourceCode, l.PrimaryKey)}: {l.Action}", l.CreatedBy, l.Timestamp, l.Snapshot))];
    }

    // Every action (added, modified, removed) names the resource: "Counter 103 (#3685)", or "Counter — (#3685)" without a code.
    private static string ResourceLabel(string label, string? code, string primaryKeyJson) =>
        $"{label} {(string.IsNullOrWhiteSpace(code) ? "—" : code)} (#{ResourceId(primaryKeyJson)?.ToString() ?? "—"})";

    private static long? ResourceId(string primaryKeyJson)
    {
        try
        {
            using var key = JsonDocument.Parse(primaryKeyJson);
            return key.RootElement.TryGetProperty("Id", out var id) && id.TryGetInt64(out var value) ? value : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
