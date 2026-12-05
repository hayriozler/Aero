using Aero.Fids.Application.Persistence;
using Aero.Fids.Contracts.Responses;
using Aero.Fids.Domain;
using Aero.Fids.Domain.Boards;
using Aero.Fids.Domain.ScreenDesigns;
using Aero.Shared.Application.Tenancy;
using Microsoft.EntityFrameworkCore;
using System.Text;

namespace Aero.Fids.Application.ScreenDesigns;

public sealed class ScreenDesignService(
    IFidsDbContext db, ITenantContext tenant, IBaseScreenDesigns baseDesigns, IScreenDesignResolver resolver,
    IScreenDesignNotifier notifier, TimeProvider clock) : IScreenDesignService
{
    public async Task<IReadOnlyList<ScreenDesignResponse>> ListAsync(CancellationToken ct) =>
        await db.ScreenDesignSet.AsNoTracking()
            .OrderBy(d => d.ScreenType).ThenBy(d => d.Name)
            .Select(d => new ScreenDesignResponse(
                d.Id, d.Name, d.ScreenType, d.Description, d.IsDefault, d.PublishedVersionId,
                d.Versions.Where(v => v.Id == d.PublishedVersionId).Select(v => (int?)v.Number).FirstOrDefault(),
                d.Versions.Count,
                db.DisplayClientSet.Count(c => c.ScreenDesignId == d.Id),
                d.CreatedAt, d.UpdatedAt))
            .ToListAsync(ct);

    public async Task<IReadOnlyList<ScreenDesignVersionResponse>> ListVersionsAsync(long designId, CancellationToken ct)
    {
        var design = await FindAsync(designId, ct);
        return await db.ScreenDesignVersionSet.AsNoTracking()
            .Where(v => v.ScreenDesignId == designId)
            .OrderByDescending(v => v.Number)
            .Select(v => new ScreenDesignVersionResponse(
                v.Id, v.Number, v.EntryFile, v.Note, v.CreatedAt, v.PublishedAt, v.Id == design.PublishedVersionId,
                v.Files.Count, v.Files.Sum(f => (long)f.Size)))
            .ToListAsync(ct);
    }

    public async Task<ScreenDesignResponse> CreateFromBaseAsync(
        string name, string screenType, string? description, string baseKey, CancellationToken ct)
    {
        var baseDesign = baseDesigns.Find(baseKey) ?? throw new FidsValidationException($"There is no base design '{baseKey}'.");
        if (!baseDesign.Supports(screenType))
            throw new FidsValidationException($"The {baseDesign.Name} design cannot show {screenType} screens.");

        var files = ScreenDesignPackage.Validate(baseDesigns.GetFiles(baseKey));
        return await CreateAsync(name, screenType, description, files, baseDesign.EntryFile, $"Copy of the {baseDesign.Name} design", ct);
    }

    public async Task<ScreenDesignResponse> CreateFromZipAsync(string name, string screenType, string? description, Stream zip, CancellationToken ct)
    {
        var files = await ReadZipAsync(zip, ct);
        return await CreateAsync(name, screenType, description, files, ScreenDesignPackage.FindEntryFile(files), "Uploaded", ct);
    }

    public async Task<ScreenDesignResponse> UpdateAsync(long designId, string name, string? description, CancellationToken ct)
    {
        var design = await FindAsync(designId, ct);
        name = await ValidateNameAsync(name, designId, ct);
        design.Rename(name, Trimmed(description), clock.GetUtcNow());
        await db.SaveChangesAsync(ct);
        return await GetAsync(designId, ct);
    }

    public async Task DeleteAsync(long designId, CancellationToken ct)
    {
        var design = await FindAsync(designId, ct);
        var users = await db.DisplayClientSet.Where(c => c.ScreenDesignId == designId).Select(c => c.Name).OrderBy(n => n).ToListAsync(ct);
        if (users.Count > 0)
            throw new FidsValidationException($"'{design.Name}' is used by {string.Join(", ", users)}. Give those display clients another design first.");

        var wasLive = design.IsDefault && design.PublishedVersionId is not null;
        db.ScreenDesignSet.Remove(design);
        await db.SaveChangesAsync(ct);
        await ChangedAsync(wasLive, ct);
    }

    public async Task<ScreenDesignVersionResponse> UploadVersionAsync(long designId, Stream zip, string? note, CancellationToken ct)
    {
        var design = await FindAsync(designId, ct, withVersions: true);
        var files = await ReadZipAsync(zip, ct);
        var version = design.AddVersion(
            ScreenDesignPackage.FindEntryFile(files), Trimmed(note) ?? "Uploaded", files.Select(ScreenDesignPackage.ToEntity), clock.GetUtcNow());
        await db.SaveChangesAsync(ct);
        return (await ListVersionsAsync(designId, ct)).First(v => v.Id == version.Id);
    }

    public async Task PublishAsync(long designId, long versionId, CancellationToken ct)
    {
        var design = await FindAsync(designId, ct, withVersions: true);
        var version = design.Versions.FirstOrDefault(v => v.Id == versionId)
            ?? throw new FidsValidationException($"Design '{design.Name}' has no version {versionId}.");
        design.Publish(version, clock.GetUtcNow());
        await db.SaveChangesAsync(ct);
        await ChangedAsync(true, ct);
    }

    public async Task DeleteVersionAsync(long designId, long versionId, CancellationToken ct)
    {
        var design = await FindAsync(designId, ct);
        var version = await db.ScreenDesignVersionSet.FirstOrDefaultAsync(v => v.Id == versionId && v.ScreenDesignId == designId, ct)
            ?? throw new FidsValidationException($"Design '{design.Name}' has no version {versionId}.");
        if (design.PublishedVersionId == versionId)
            throw new FidsValidationException($"Version {version.Number} is the published version. Publish another version first.");

        db.ScreenDesignVersionSet.Remove(version);
        await db.SaveChangesAsync(ct);
    }

    public async Task SetDefaultAsync(long designId, bool isDefault, CancellationToken ct)
    {
        var design = await FindAsync(designId, ct);
        var now = clock.GetUtcNow();
        if (isDefault)
        {
            // One default per screen type (a unique index): clear the old one before setting the new one.
            var current = await db.ScreenDesignSet
                .Where(d => d.IsDefault && d.ScreenType == design.ScreenType && d.Id != designId).ToListAsync(ct);
            foreach (var other in current)
                other.SetDefault(false, now);
            if (current.Count > 0)
                await db.SaveChangesAsync(ct);
        }

        design.SetDefault(isDefault, now);
        await db.SaveChangesAsync(ct);
        await ChangedAsync(true, ct);
    }

    public async Task<IReadOnlyList<PackageFile>> GetVersionFilesAsync(long designId, long versionId, CancellationToken ct)
    {
        var version = await FindVersionAsync(designId, versionId, ct);
        return await db.ScreenDesignFileSet.AsNoTracking()
            .Where(f => f.ScreenDesignVersionId == version.Id)
            .Select(f => new PackageFile(f.Path, f.Content))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<ScreenDesignFileResponse>> ListFilesAsync(long designId, long versionId, CancellationToken ct)
    {
        var version = await FindVersionAsync(designId, versionId, ct);
        var files = await db.ScreenDesignFileSet.AsNoTracking()
            .Where(f => f.ScreenDesignVersionId == version.Id)
            .Select(f => new { f.Path, f.ContentType, f.Size })
            .ToListAsync(ct);
        return [.. files
            .OrderBy(f => f.Path.Contains('/')).ThenBy(f => f.Path, StringComparer.OrdinalIgnoreCase)
            .Select(f => new ScreenDesignFileResponse(f.Path, f.ContentType, f.Size, ScreenDesignPackage.IsText(f.Path)))];
    }

    public async Task<string> ReadTextFileAsync(long designId, long versionId, string path, CancellationToken ct)
    {
        var version = await FindVersionAsync(designId, versionId, ct);
        if (!ScreenDesignPackage.IsText(path))
            throw new FidsValidationException($"'{path}' is not a text file.");

        var content = await db.ScreenDesignFileSet.AsNoTracking()
            .Where(f => f.ScreenDesignVersionId == version.Id && f.Path == path)
            .Select(f => f.Content)
            .FirstOrDefaultAsync(ct)
            ?? throw new FidsValidationException($"Version {version.Number} has no file '{path}'.");
        return Encoding.UTF8.GetString(content);
    }

    public async Task<ScreenDesignVersionResponse> SaveVersionAsync(
        long designId, long fromVersionId, IReadOnlyDictionary<string, string?> changes, string? note, CancellationToken ct)
    {
        var design = await FindAsync(designId, ct, withVersions: true);
        var from = design.Versions.FirstOrDefault(v => v.Id == fromVersionId)
            ?? throw new FidsValidationException($"Design '{design.Name}' has no version {fromVersionId}.");
        if (changes.Count == 0)
            throw new FidsValidationException("Nothing was changed.");

        var files = (await GetVersionFilesAsync(designId, fromVersionId, ct))
            .ToDictionary(f => f.Path, f => f.Content, StringComparer.OrdinalIgnoreCase);
        foreach (var (rawPath, text) in changes)
        {
            var path = ScreenDesignPackage.NormalizePath(rawPath);
            if (text is null)
            {
                files.Remove(path);
                continue;
            }

            if (!ScreenDesignPackage.IsText(path))
                throw new FidsValidationException($"'{path}' is not a text file: only text files can be edited here.");
            files[path] = Encoding.UTF8.GetBytes(text);
        }

        var result = ScreenDesignPackage.Validate([.. files.Select(f => new PackageFile(f.Key, f.Value))]);
        var entry = result.Any(f => f.Path == from.EntryFile) ? from.EntryFile : ScreenDesignPackage.FindEntryFile(result);
        var version = design.AddVersion(
            entry, Trimmed(note) ?? $"Edited from version {from.Number}", result.Select(ScreenDesignPackage.ToEntity), clock.GetUtcNow());
        await db.SaveChangesAsync(ct);
        return (await ListVersionsAsync(designId, ct)).First(v => v.Id == version.Id);
    }

    private async Task<ScreenDesignVersion> FindVersionAsync(long designId, long versionId, CancellationToken ct) =>
        await db.ScreenDesignVersionSet.AsNoTracking().FirstOrDefaultAsync(v => v.Id == versionId && v.ScreenDesignId == designId, ct)
        ?? throw new FidsValidationException($"Screen design {designId} has no version {versionId}.");

    private async Task<ScreenDesignResponse> CreateAsync(
        string name, string screenType, string? description, IReadOnlyList<PackageFile> files, string entryFile, string note, CancellationToken ct)
    {
        name = await ValidateNameAsync(name, null, ct);
        if (!DisplayClientTypes.All.Contains(screenType))
            throw new FidsValidationException($"Screen type must be one of: {string.Join(", ", DisplayClientTypes.All)}.");

        var now = clock.GetUtcNow();
        var design = ScreenDesign.Create(name, screenType, Trimmed(description), now);
        design.AddVersion(entryFile, note, files.Select(ScreenDesignPackage.ToEntity), now);
        db.ScreenDesignSet.Add(design);
        await db.SaveChangesAsync(ct);
        return await GetAsync(design.Id, ct);
    }

    private async Task<ScreenDesignResponse> GetAsync(long designId, CancellationToken ct) =>
        (await ListAsync(ct)).First(d => d.Id == designId);

    private async Task<ScreenDesign> FindAsync(long designId, CancellationToken ct, bool withVersions = false)
    {
        IQueryable<ScreenDesign> query = withVersions ? db.ScreenDesignSet.Include(d => d.Versions) : db.ScreenDesignSet;
        return await query.FirstOrDefaultAsync(d => d.Id == designId, ct)
            ?? throw new FidsValidationException($"Screen design {designId} was not found.");
    }

    private async Task<string> ValidateNameAsync(string name, long? excludingId, CancellationToken ct)
    {
        name = name?.Trim() ?? string.Empty;
        if (name.Length == 0)
            throw new FidsValidationException("Name is required.");
        if (name.Length > 100)
            throw new FidsValidationException("Name can be at most 100 characters.");
        if (await db.ScreenDesignSet.AnyAsync(d => d.Name == name && d.Id != excludingId, ct))
            throw new FidsValidationException($"A screen design named '{name}' already exists.");
        return name;
    }

    // ZipArchive needs a seekable stream, and an upload (a browser file in Blazor) is not one.
    private static async Task<IReadOnlyList<PackageFile>> ReadZipAsync(Stream zip, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await zip.ReadAsync(chunk, ct)) > 0)
        {
            if (buffer.Length + read > ScreenDesignPackage.MaxUploadBytes)
                throw new FidsValidationException($"The zip is larger than {ScreenDesignPackage.MaxUploadBytes / (1024 * 1024)} MB.");
            buffer.Write(chunk, 0, read);
        }

        buffer.Position = 0;
        return ScreenDesignPackage.ReadZip(buffer);
    }

    // Screens only need to look again when what they show may have changed.
    private async Task ChangedAsync(bool screensAffected, CancellationToken ct)
    {
        resolver.Invalidate(tenant.TenantId);
        if (screensAffected)
            await notifier.DesignsChangedAsync(tenant.TenantId, ct);
    }

    private static string? Trimmed(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
