using Aero.Fids.Application.ScreenDesigns;

namespace Aero.Fids.Web.ScreenDesigns;

// Where design files are served. A tenant's version is in the path, and versions never change, so screens can cache
// its files for good; publishing another version gives the screen a new address.
public static class ScreenDesignUrls
{
    public const string Prefix = "/screen-designs";

    public static string For(string tenantId, ResolvedScreenDesign design) => design.BaseKey is { } key
        ? $"{Prefix}/base/{Uri.EscapeDataString(key)}/{design.EntryFile}"
        : ForVersion(tenantId, design.DesignId!.Value, design.VersionId!.Value, design.EntryFile);

    public static string ForVersion(string tenantId, long designId, long versionId, string entryFile) =>
        $"{Prefix}/{Uri.EscapeDataString(tenantId)}/{designId}/{versionId}/{entryFile}";
}
