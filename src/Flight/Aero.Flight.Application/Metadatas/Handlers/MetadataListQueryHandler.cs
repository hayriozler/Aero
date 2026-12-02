using Aero.Flight.Application.Interfaces;
using Aero.Flight.Application.Metadatas.Queries;
using Aero.Shared.Application;
using Microsoft.EntityFrameworkCore;

namespace Aero.Flight.Application.Metadatas.Handlers;

public sealed class MetadataListQueryHandler<TEntity, TResponse>(
    IFlightDbContext db, IMetadataReader<TEntity, TResponse> reader)
    : IQueryHandler<MetadataListQuery<TEntity>, IReadOnlyList<TResponse>>
    where TEntity : class
{
    public async Task<IReadOnlyList<TResponse>> HandleAsync(MetadataListQuery<TEntity> query, CancellationToken ct) =>
        await db.Query<TEntity>()
            .OrderBy(reader.CodeSelector)
            .Select(reader.Projection)
            .ToListAsync(ct);
}
