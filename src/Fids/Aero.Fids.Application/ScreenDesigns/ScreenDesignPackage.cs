using Aero.Fids.Domain;
using Aero.Fids.Domain.ScreenDesigns;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Aero.Fids.Application.ScreenDesigns;

public sealed record PackageFile(string Path, byte[] Content);

// Reads and writes the zip a screen design is uploaded and downloaded as, and decides which files a design may hold.
// Design files are served to public screens, so only static web files are accepted, with limits on count and size.
public static partial class ScreenDesignPackage
{
    public const string DefaultEntryFile = "index.html";
    public const int MaxFiles = 200;
    public const int MaxFileBytes = 5 * 1024 * 1024;
    public const int MaxTotalBytes = 20 * 1024 * 1024;
    // The upload itself; a zip is never larger than what it holds by much.
    public const long MaxUploadBytes = MaxTotalBytes + (MaxTotalBytes / 10);

    private static readonly Dictionary<string, string> _contentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".html"] = "text/html; charset=utf-8",
        [".htm"] = "text/html; charset=utf-8",
        [".css"] = "text/css; charset=utf-8",
        [".js"] = "text/javascript; charset=utf-8",
        [".mjs"] = "text/javascript; charset=utf-8",
        [".json"] = "application/json; charset=utf-8",
        [".txt"] = "text/plain; charset=utf-8",
        [".md"] = "text/markdown; charset=utf-8",
        [".svg"] = "image/svg+xml",
        [".png"] = "image/png",
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".gif"] = "image/gif",
        [".webp"] = "image/webp",
        [".ico"] = "image/x-icon",
        [".woff"] = "font/woff",
        [".woff2"] = "font/woff2",
        [".ttf"] = "font/ttf",
        [".otf"] = "font/otf",
    };

    public static IReadOnlyCollection<string> AllowedExtensions => _contentTypes.Keys;

    public static string? ContentTypeOf(string path) =>
        _contentTypes.GetValueOrDefault(System.IO.Path.GetExtension(path));

    // Letters, digits, dot, dash and underscore in each segment; no empty, "." or ".." segments.
    [GeneratedRegex(@"^[A-Za-z0-9_\-][A-Za-z0-9._\-]*(/[A-Za-z0-9_\-][A-Za-z0-9._\-]*)*$")]
    private static partial Regex SafePath();

    public static string NormalizePath(string path)
    {
        var normalized = path.Replace('\\', '/').Trim();
        if (normalized.Length is 0 or > 260 || !SafePath().IsMatch(normalized) || normalized.Split('/').Any(s => s.Contains("..", StringComparison.Ordinal)))
            throw new FidsValidationException(
                $"'{path}' is not a valid file name: use letters, digits, '.', '-' and '_' in names, and '/' between folders.");
        return normalized;
    }

    // Reads a zip into the files of a design version. A zip of one folder is taken as that folder's contents,
    // so zipping the design folder itself or its contents both work. Folders, hidden files and macOS metadata
    // are skipped.
    public static IReadOnlyList<PackageFile> ReadZip(Stream zip)
    {
        ZipArchive archive;
        try
        {
            archive = new ZipArchive(zip, ZipArchiveMode.Read, leaveOpen: true);
        }
        catch (InvalidDataException)
        {
            throw new FidsValidationException("The file is not a valid zip archive.");
        }

        using (archive)
        {
            var all = archive.Entries.Where(e => !IsSkipped(e.FullName)).ToList();
            var root = all.Count == 0 ? string.Empty : CommonRootFolder(all.Select(e => e.FullName.Replace('\\', '/')).ToList());
            var entries = all
                .Select(e => (Entry: e, Path: e.FullName.Replace('\\', '/')[root.Length..]))
                .Where(e => !IsServerFolder(e.Path))
                .ToList();
            if (entries.Count == 0)
                throw new FidsValidationException("The zip holds no files.");
            if (entries.Count > MaxFiles)
                throw new FidsValidationException($"A design can hold at most {MaxFiles} files; the zip holds {entries.Count}.");

            var files = new List<PackageFile>(entries.Count);
            long total = 0;
            foreach (var (entry, relativePath) in entries)
            {
                var path = NormalizePath(relativePath);
                var content = ReadBounded(entry, path);
                total += content.Length;
                if (total > MaxTotalBytes)
                    throw new FidsValidationException($"A design can hold at most {MaxTotalBytes / (1024 * 1024)} MB of files.");
                files.Add(new PackageFile(path, content));
            }

            return Validate(files);
        }
    }

    // Checks the files of a version, from a zip or from the base design.
    public static IReadOnlyList<PackageFile> Validate(IReadOnlyList<PackageFile> files)
    {
        if (files.Count == 0)
            throw new FidsValidationException("A design needs at least one file.");

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in files)
        {
            if (!seen.Add(file.Path))
                throw new FidsValidationException($"'{file.Path}' is in the design twice.");
            if (ContentTypeOf(file.Path) is null)
                throw new FidsValidationException(
                    $"'{file.Path}' is not allowed. A design can hold only these file types: {string.Join(", ", AllowedExtensions.Order())}.");
            if (file.Content.Length > MaxFileBytes)
                throw new FidsValidationException($"'{file.Path}' is larger than {MaxFileBytes / (1024 * 1024)} MB.");
        }

        return files;
    }

    // index.html if there is one, otherwise the only HTML page at the top.
    public static string FindEntryFile(IReadOnlyList<PackageFile> files)
    {
        if (files.Any(f => f.Path == DefaultEntryFile))
            return DefaultEntryFile;

        var pages = files.Where(f => !f.Path.Contains('/') && IsHtml(f.Path)).ToList();
        return pages.Count == 1
            ? pages[0].Path
            : throw new FidsValidationException("The design needs an index.html at its top level: that is the page a screen opens.");
    }

    public static ScreenDesignFile ToEntity(PackageFile file) =>
        ScreenDesignFile.Create(file.Path, ContentTypeOf(file.Path)!, file.Content, Convert.ToHexStringLower(SHA256.HashData(file.Content)));

    public static byte[] WriteZip(IEnumerable<PackageFile> files)
    {
        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var file in files.OrderBy(f => f.Path, StringComparer.Ordinal))
            {
                var entry = archive.CreateEntry(file.Path, CompressionLevel.Optimal);
                using var stream = entry.Open();
                stream.Write(file.Content);
            }
        }

        return buffer.ToArray();
    }

    // The developer kit's copies of what the server serves itself (/sdk/v1/..., /lib/signalr/...): never part of a design.
    public static readonly IReadOnlyList<string> ServerFolders = ["sdk", "lib"];

    private static bool IsServerFolder(string path) =>
        ServerFolders.Any(folder => path.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase));

    // Files a designer can edit in the admin page.
    public static bool IsText(string path) =>
        System.IO.Path.GetExtension(path).ToLowerInvariant() is ".html" or ".htm" or ".css" or ".js" or ".mjs" or ".json" or ".txt" or ".md" or ".svg";

    private static bool IsHtml(string path) =>
        path.EndsWith(".html", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".htm", StringComparison.OrdinalIgnoreCase);

    private static bool IsSkipped(string fullName)
    {
        var name = fullName.Replace('\\', '/');
        if (name.EndsWith('/'))
            return true;
        var segments = name.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return segments.Any(s => s.StartsWith('.') || s == "__MACOSX") || segments[^1] is "Thumbs.db" or "desktop.ini";
    }

    private static string CommonRootFolder(IReadOnlyList<string> names)
    {
        var first = names[0];
        var slash = first.IndexOf('/');
        if (slash <= 0)
            return string.Empty;
        var root = first[..(slash + 1)];
        return names.All(n => n.StartsWith(root, StringComparison.Ordinal)) ? root : string.Empty;
    }

    // Reads at most the file limit, whatever size the zip claims, so a zip bomb cannot exhaust memory.
    private static byte[] ReadBounded(ZipArchiveEntry entry, string path)
    {
        if (entry.Length > MaxFileBytes)
            throw new FidsValidationException($"'{path}' is larger than {MaxFileBytes / (1024 * 1024)} MB.");

        using var source = entry.Open();
        using var target = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = source.Read(chunk, 0, chunk.Length)) > 0)
        {
            if (target.Length + read > MaxFileBytes)
                throw new FidsValidationException($"'{path}' is larger than {MaxFileBytes / (1024 * 1024)} MB.");
            target.Write(chunk, 0, read);
        }

        return target.ToArray();
    }
}
