using Aero.Flight.Application.Interfaces;
using Aero.Flight.Application.Metadatas.Queries;
using Aero.Shared.Application;
using Aero.Shared.Application.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Aero.Flight.Application.Metadatas.Handlers;

internal sealed class CachedMetadataListQueryHandler<TEntity, TResponse>(
    IFlightDbContext db,
    IMetadataReader<TEntity, TResponse> reader,
    IMemoryCache cache,
    ITenantContext tenant)
    : IQueryHandler<MetadataListQuery<TEntity>, IReadOnlyList<TResponse>>
    where TEntity : class
{
    public Task<IReadOnlyList<TResponse>> HandleAsync(MetadataListQuery<TEntity> query, CancellationToken ct)
    {
        var key = MetadataCacheKeys.List<TEntity>(tenant.TenantId);
        return cache.GetOrCreateAsync(key, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = MetadataCacheDuration.Lookup;
            return (IReadOnlyList<TResponse>)await db.Query<TEntity>().AsNoTracking()
                .OrderBy(reader.CodeSelector)
                .Select(reader.Projection)
                .ToListAsync(ct);
        })!;
    }
}
