using Aero.Fids.Application.Persistence;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Domain;
using Microsoft.EntityFrameworkCore;
using System.Collections.Concurrent;

namespace Aero.Fids.Application.ScreenDesigns;

// A singleton for every tenant: it gets the tenant per call and opens that tenant's FIDS database. Which designs
// are published is cached per tenant until ScreenDesignService changes something; file contents are not cached,
// because screens cache them (a published version never changes).
public sealed class ScreenDesignResolver(
    IFidsDbContextFactory dbFactory, ITenantStore tenantStore, IBaseScreenDesigns baseDesigns) : IScreenDesignResolver
{
    private sealed record PublishedDesign(long Id, string ScreenType, bool IsDefault, long VersionId, string EntryFile);

    private readonly ConcurrentDictionary<string, Task<IReadOnlyList<PublishedDesign>>> _byTenant = new(StringComparer.OrdinalIgnoreCase);

    public async Task<ResolvedScreenDesign?> ResolveAsync(string tenantId, string screenType, long? screenDesignId, CancellationToken ct)
    {
        var published = await GetPublishedAsync(tenantId, ct);
        var design =
            published.FirstOrDefault(d => d.Id == screenDesignId && string.Equals(d.ScreenType, screenType, StringComparison.OrdinalIgnoreCase))
            ?? published.FirstOrDefault(d => d.IsDefault && string.Equals(d.ScreenType, screenType, StringComparison.OrdinalIgnoreCase));
        if (design is not null)
            return ResolvedScreenDesign.Tenant(design.Id, design.VersionId, design.EntryFile);

        return baseDesigns.ForScreenType(screenType) is { } baseDesign ? ResolvedScreenDesign.Base(baseDesign) : null;
    }

    public async Task<ScreenDesignFileContent?> GetFileAsync(string tenantId, long designId, long versionId, string path, CancellationToken ct)
    {
        await using var db = await CreateDbAsync(tenantId, ct);
        var file = await db.ScreenDesignFileSet.AsNoTracking()
            .Where(f => f.ScreenDesignVersionId == versionId && f.Path == path &&
                        db.ScreenDesignVersionSet.Any(v => v.Id == versionId && v.ScreenDesignId == designId))
            .Select(f => new ScreenDesignFileContent(f.Content, f.ContentType, f.Hash))
            .FirstOrDefaultAsync(ct);
        return file;
    }

    public void Invalidate(string tenantId) => _byTenant.TryRemove(tenantId, out _);

    private async Task<IReadOnlyList<PublishedDesign>> GetPublishedAsync(string tenantId, CancellationToken ct)
    {
        var task = _byTenant.GetOrAdd(tenantId, id => LoadAsync(id, ct));
        try
        {
            return await task;
        }
        catch
        {
            _byTenant.TryRemove(new KeyValuePair<string, Task<IReadOnlyList<PublishedDesign>>>(tenantId, task));
            throw;
        }
    }

    private async Task<IReadOnlyList<PublishedDesign>> LoadAsync(string tenantId, CancellationToken ct)
    {
        await using var db = await CreateDbAsync(tenantId, ct);
        return await db.ScreenDesignSet.AsNoTracking()
            .Where(d => d.PublishedVersionId != null)
            .Join(db.ScreenDesignVersionSet, d => d.PublishedVersionId, v => v.Id,
                (d, v) => new PublishedDesign(d.Id, d.ScreenType, d.IsDefault, v.Id, v.EntryFile))
            .ToListAsync(ct);
    }

    private async Task<IFidsDbContext> CreateDbAsync(string tenantId, CancellationToken ct)
    {
        var connectionString = await tenantStore.GetRequiredSettingValueAsync(tenantId, TenantInterfaceSettingConst.FidsConnectionStringKey, ct);
        return dbFactory.Create(connectionString);
    }
}
