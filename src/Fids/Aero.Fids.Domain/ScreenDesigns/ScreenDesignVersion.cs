namespace Aero.Fids.Domain.ScreenDesigns;

// The files of a design at one point in time. A version never changes once it is created: an edit or an
// upload makes the next version.
public sealed class ScreenDesignVersion
{
    public long Id { get; private set; }
    public long ScreenDesignId { get; private set; }
    public int Number { get; private set; }
    // The page a screen opens, relative to the version's root, e.g. index.html.
    public string EntryFile { get; private set; } = string.Empty;
    public string? Note { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    // When this version was last made the live one.
    public DateTimeOffset? PublishedAt { get; private set; }

    public List<ScreenDesignFile> Files { get; private set; } = [];

    private ScreenDesignVersion() { }

    internal static ScreenDesignVersion Create(int number, string entryFile, string? note, IEnumerable<ScreenDesignFile> files, DateTimeOffset now) => new()
    {
        Number = number,
        EntryFile = entryFile,
        Note = note,
        CreatedAt = now,
        Files = [.. files],
    };

    internal void MarkPublished(DateTimeOffset now) => PublishedAt = now;
}
