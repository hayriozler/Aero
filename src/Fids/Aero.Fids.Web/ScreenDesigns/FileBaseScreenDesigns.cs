using Aero.Fids.Application.ScreenDesigns;
using System.Text.Json;

namespace Aero.Fids.Web.ScreenDesigns;

// The base designs that ship with FIDS: each folder under BaseScreenDesigns (copied to the output) is one, described
// by its design.json. They are read once at startup; the manifest itself is not one of the design's files.
public sealed class FileBaseScreenDesigns : IBaseScreenDesigns
{
    private const string _manifestFile = "design.json";

    private sealed record Manifest(string Name, string? Description, string? EntryFile, string[] ScreenTypes);

    private sealed record Loaded(BaseScreenDesign Design, IReadOnlyList<PackageFile> Files);

    private readonly Dictionary<string, Loaded> _designs = [with(StringComparer.OrdinalIgnoreCase)];

    public FileBaseScreenDesigns(string root)
    {
        if (!Directory.Exists(root))
            throw new InvalidOperationException($"The base screen designs folder '{root}' does not exist.");

        foreach (var folder in Directory.GetDirectories(root).Order(StringComparer.Ordinal))
        {
            var key = Path.GetFileName(folder);
            var manifestPath = Path.Combine(folder, _manifestFile);
            var manifest = JsonSerializer.Deserialize<Manifest>(File.ReadAllText(manifestPath), JsonSerializerOptions.Web)
                ?? throw new InvalidOperationException($"'{manifestPath}' is empty.");

            var files = Directory.GetFiles(folder, "*", SearchOption.AllDirectories)
                .Where(f => !string.Equals(Path.GetFileName(f), _manifestFile, StringComparison.OrdinalIgnoreCase))
                .Select(f => new PackageFile(
                    ScreenDesignPackage.NormalizePath(Path.GetRelativePath(folder, f)), File.ReadAllBytes(f)))
                .ToList();
            ScreenDesignPackage.Validate(files);

            var entry = manifest.EntryFile ?? ScreenDesignPackage.DefaultEntryFile;
            if (!files.Exists(f => f.Path == entry))
                throw new InvalidOperationException($"Base screen design '{key}' has no entry file '{entry}'.");

            _designs[key] = new Loaded(
                new BaseScreenDesign(key, manifest.Name, manifest.Description ?? string.Empty, entry, manifest.ScreenTypes), files);
        }

        All = [.. _designs.Values.Select(d => d.Design)];
    }

    public IReadOnlyList<BaseScreenDesign> All { get; }

    public BaseScreenDesign? Find(string key) => _designs.GetValueOrDefault(key)?.Design;

    public BaseScreenDesign? ForScreenType(string screenType) => All.FirstOrDefault(d => d.Supports(screenType));

    public PackageFile? GetFile(string key, string path) =>
        _designs.GetValueOrDefault(key)?.Files.FirstOrDefault(f => f.Path == path);

    public IReadOnlyList<PackageFile> GetFiles(string key) => _designs.GetValueOrDefault(key)?.Files ?? [];
}
