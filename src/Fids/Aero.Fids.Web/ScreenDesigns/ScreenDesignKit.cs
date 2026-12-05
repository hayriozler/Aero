using Aero.Fids.Application.ScreenDesigns;
using Microsoft.Extensions.FileProviders;

namespace Aero.Fids.Web.ScreenDesigns;

// What a downloaded design comes with, so a designer can work on it away from the server: the kit's README and
// sample data (ScreenDesignKit folder, copied to the output), and copies of the SDK and SignalR the page loads from
// the server. ScreenDesignPackage leaves the sdk/ and lib/ copies out when the zip is uploaded again.
public sealed class ScreenDesignKit
{
    private static readonly string[] _serverFiles = ["sdk/v1/fids-client.js", "lib/signalr/signalr.min.js"];

    private readonly IReadOnlyList<PackageFile> _kitFiles;
    private readonly IFileProvider _webRoot;

    public ScreenDesignKit(string root, IFileProvider webRoot)
    {
        if (!Directory.Exists(root))
            throw new InvalidOperationException($"The screen design kit folder '{root}' does not exist.");

        _kitFiles = [.. Directory.GetFiles(root, "*", SearchOption.AllDirectories)
            .Select(f => new PackageFile(ScreenDesignPackage.NormalizePath(Path.GetRelativePath(root, f)), File.ReadAllBytes(f)))];
        _webRoot = webRoot;
    }

    // The design's own files win over the kit's: a design may have a README of its own.
    public byte[] Zip(IReadOnlyList<PackageFile> designFiles)
    {
        var files = designFiles.ToDictionary(f => f.Path, StringComparer.OrdinalIgnoreCase);
        foreach (var file in _kitFiles)
            files.TryAdd(file.Path, file);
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
