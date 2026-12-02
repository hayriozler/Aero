using Aero.Flight.Application.Metadatas;
using Aero.Shared.Contracts.Responses;
using Aero.Shared.Domain;
using Aero.Shared.Application.Persistence;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using Aero.Shared.Application;
using Aero.Flight.Application.Metadatas.Queries;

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
