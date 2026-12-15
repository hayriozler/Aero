using Aero.Flight.Application.Metadatas.Queries;
using Aero.Shared.Application;
using Aero.Shared.Application.Tenancy;
using Microsoft.Extensions.Caching.Memory;

namespace Aero.Flight.Application.Metadatas.Handlers;

internal static class MetadataCacheDuration
{
    // The owner wants lookup lists at most 5 seconds old, so neither kind is cached for longer.
    public static readonly TimeSpan Lookup = TimeSpan.FromSeconds(5);

    public static readonly TimeSpan Crud = TimeSpan.FromSeconds(5);
}

internal static class MetadataCacheKeys
{
    public static string List<TEntity>(string tenantId) => $"refdata:{tenantId}:{typeof(TEntity).Name}:list";
    public static string Get<TEntity>(string tenantId, string id) => $"refdata:{tenantId}:{typeof(TEntity).Name}:get:{id}";
}

internal sealed class CachedMetadataGetQueryHandler<TEntity, TResponse>(
    MetadataGetQueryHandler<TEntity, TResponse> inner,
    IMemoryCache cache,
    ITenantContext tenant,
    TimeSpan duration)
    : IQueryHandler<MetadataGetQuery<TEntity>, TResponse?>
    where TEntity : class
{
    public Task<TResponse?> HandleAsync(MetadataGetQuery<TEntity> query, CancellationToken ct)
    {
        var key = MetadataCacheKeys.Get<TEntity>(tenant.TenantId, query.Id);
        return cache.GetOrCreateAsync(key, entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = duration;
            return inner.HandleAsync(query, ct);
        });
    }
}
