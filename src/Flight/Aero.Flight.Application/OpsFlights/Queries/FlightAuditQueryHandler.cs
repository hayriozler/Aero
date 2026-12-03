using Aero.Flight.Application.Metadatas.Queries;
using Aero.Shared.Application;
using Aero.Shared.Application.Persistence;
using Aero.Shared.Contracts.Responses;
using Aero.Shared.Domain;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace Aero.Flight.Application.OpsFlights.Queries;

public sealed class FlightAuditQueryHandler<TEntity, TLog>(IDataStoreContext db)
    : IQueryHandler<MetadataAuditQuery<TEntity>, IReadOnlyList<AuditEntryResponse>>
    where TLog : AuditLogBase
{
    public async Task<IReadOnlyList<AuditEntryResponse>> HandleAsync(MetadataAuditQuery<TEntity> query, CancellationToken ct)
    {
        var primaryKeyJson = JsonSerializer.Serialize(new Dictionary<string, object?> { ["Id"] = long.Parse(query.Id) });

        var logs = await db.Query<TLog>()
            .Where(l => l.PrimaryKey == primaryKeyJson)
            .OrderByDescending(l => l.Timestamp)
            .ToListAsync(ct);

        return [.. logs.Select(l => new AuditEntryResponse(l.Id, l.Action, l.CreatedBy, l.Timestamp, l.Snapshot))];
    }
}
