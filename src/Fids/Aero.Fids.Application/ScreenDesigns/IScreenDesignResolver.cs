namespace Aero.Fids.Application.ScreenDesigns;

// The design a screen opens: one of the tenant's own (a published version) or a base design.
public sealed record ResolvedScreenDesign(string? BaseKey, long? DesignId, long? VersionId, string EntryFile)
{
    public static ResolvedScreenDesign Base(BaseScreenDesign design) => new(design.Key, null, null, design.EntryFile);
    public static ResolvedScreenDesign Tenant(long designId, long versionId, string entryFile) => new(null, designId, versionId, entryFile);
}

public sealed record ScreenDesignFileContent(byte[] Content, string ContentType, string Hash);

public interface IScreenDesignResolver
{
    // The display client's own design, else the tenant's default for its type, else the base design for its type.
    // A design without a published version is skipped. Null when nothing can show the type.
    Task<ResolvedScreenDesign?> ResolveAsync(string tenantId, string screenType, long? screenDesignId, CancellationToken ct);

    Task<ScreenDesignFileContent?> GetFileAsync(string tenantId, long designId, long versionId, string path, CancellationToken ct);

    void Invalidate(string tenantId);
}
