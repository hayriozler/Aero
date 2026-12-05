namespace Aero.Fids.Application.ScreenDesigns;

// A design that ships with FIDS. Screens of a tenant that has no design of its own show it, and a tenant's
// own design starts as a copy of one.
public sealed record BaseScreenDesign(string Key, string Name, string Description, string EntryFile, IReadOnlyList<string> ScreenTypes)
{
    public bool Supports(string screenType) => ScreenTypes.Contains(screenType, StringComparer.OrdinalIgnoreCase);
}

public interface IBaseScreenDesigns
{
    IReadOnlyList<BaseScreenDesign> All { get; }
    BaseScreenDesign? Find(string key);
    // The first base design that can show the screen type, or null when none can.
    BaseScreenDesign? ForScreenType(string screenType);
    // The design's files, or null when there is no such file. Paths are as in ScreenDesignPackage.
    PackageFile? GetFile(string key, string path);
    IReadOnlyList<PackageFile> GetFiles(string key);
}
