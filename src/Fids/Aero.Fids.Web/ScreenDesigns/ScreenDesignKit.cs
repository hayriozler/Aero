using Aero.Fids.Application.ScreenDesigns;
using Aero.Fids.Domain.Settings;
using System.Text.Json;
using Microsoft.Extensions.FileProviders;

namespace Aero.Fids.Web.ScreenDesigns;

// What a downloaded design comes with, so a designer can work on it away from the server: the kit's README and
// sample data (ScreenDesignKit folder, copied to the output), and copies of the SDK and SignalR the page loads from
// the server. ScreenDesignPackage leaves the sdk/ and lib/ copies out when the zip is uploaded again.
public sealed class ScreenDesignKit
{
    private static readonly string[] _serverFiles = ["sdk/v1/fids-client.js", "lib/signalr/signalr.min.js"];

    // The sample data file of each screen type (ScreenDesignKit/sample-data).
    private static readonly Dictionary<string, string> _sampleFiles = new(StringComparer.OrdinalIgnoreCase)
    {
        [Aero.Fids.Domain.Boards.DisplayClientTypes.DepartureFlightList] = "departures.json",
        [Aero.Fids.Domain.Boards.DisplayClientTypes.ArrivalFlightList] = "arrivals.json",
        [Aero.Fids.Domain.Boards.DisplayClientTypes.Counter] = "counter.json",
        [Aero.Fids.Domain.Boards.DisplayClientTypes.Gate] = "gate.json",
        [Aero.Fids.Domain.Boards.DisplayClientTypes.ArrivalBelt] = "belt.json",
        [Aero.Fids.Domain.Boards.DisplayClientTypes.DepartureBelt] = "belt.json",
    };

    public static string? SampleFileOf(string screenType) => _sampleFiles.GetValueOrDefault(screenType);

    private readonly IReadOnlyList<PackageFile> _kitFiles;
    private readonly IFileProvider _webRoot;

    public ScreenDesignKit(string root, IFileProvider webRoot)
    {
        if (!Directory.Exists(root))
            throw new InvalidOperationException($"The screen design kit folder '{root}' does not exist.");

        _kitFiles = [.. Directory.GetFiles(root, "*", SearchOption.AllDirectories)
            .Select(f => new PackageFile(ScreenDesignPackage.NormalizePath(Path.GetRelativePath(root, f)), File.ReadAllBytes(f))),
            .. SampleTexts()];
        _webRoot = webRoot;
    }

    // sample-data/texts-<lang>.json of each built-in language, what the SDK reads in sample mode (&lang=ar). Made from
    // the catalog here, so the kit never lags behind it.
    private static IEnumerable<PackageFile> SampleTexts()
    {
        var languages = new TenantScreenLanguages(
            BuiltInLanguages.All.Select(l => ScreenLanguage.Create(l.Code, l.Name, l.IsRightToLeft)),
            BuiltInLanguages.All.SelectMany(l => l.Texts.Select(t => ScreenTranslation.Create(l.Code, t.Key, t.Value))),
            null, LanguageRotation.Off);
        return BuiltInLanguages.All.Select(l => new PackageFile(
            $"sample-data/texts-{l.Code}.json",
            JsonSerializer.SerializeToUtf8Bytes(
                new { language = l.Code, rightToLeft = l.IsRightToLeft, texts = languages.TextsFor(l.Code) },
                new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true })));
    }

    // The design's own files win over the kit's: a design may have a README of its own.
    // For one screen type, only that type's sample data comes with it.
    public byte[] Zip(IReadOnlyList<PackageFile> designFiles, string? screenType = null)
    {
        var sample = screenType is null ? null : SampleFileOf(screenType);
        var files = designFiles.ToDictionary(f => f.Path, StringComparer.OrdinalIgnoreCase);
        foreach (var file in _kitFiles)
        {
            if (sample is not null && file.Path.StartsWith("sample-data/", StringComparison.OrdinalIgnoreCase) &&
                !file.Path.StartsWith("sample-data/texts-", StringComparison.OrdinalIgnoreCase) &&
                !file.Path.EndsWith("/" + sample, StringComparison.OrdinalIgnoreCase))
                continue;
            files.TryAdd(file.Path, file);
        }
        foreach (var path in _serverFiles)
            files[path] = new PackageFile(path, ReadWebRoot(path));

        return ScreenDesignPackage.WriteZip(files.Values);
    }

    private byte[] ReadWebRoot(string path)
    {
        var file = _webRoot.GetFileInfo(path);
        if (!file.Exists)
            throw new InvalidOperationException($"'{path}' is missing from wwwroot.");

        using var stream = file.CreateReadStream();
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }
}
