namespace Aero.Fids.Domain.ScreenDesigns;

// A tenant's own look for one screen type: HTML, CSS, JS and images that use the FIDS SDK to draw a data set.
// Each upload or copy is a new version; screens only ever show the published one, so a bad upload can be
// rolled back by publishing an older version.
public sealed class ScreenDesign
{
    public long Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string ScreenType { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    // The design every display client of this screen type uses unless it names its own. At most one per type.
    public bool IsDefault { get; private set; }
    public long? PublishedVersionId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? UpdatedAt { get; private set; }

    public List<ScreenDesignVersion> Versions { get; private set; } = [];

    private ScreenDesign() { }

    public static ScreenDesign Create(string name, string screenType, string? description, DateTimeOffset now) => new()
    {
        Name = name,
        ScreenType = screenType,
        Description = description,
        CreatedAt = now,
    };

    public void Rename(string name, string? description, DateTimeOffset now)
    {
        Name = name;
        Description = description;
        UpdatedAt = now;
    }

    public ScreenDesignVersion AddVersion(string entryFile, string? note, IEnumerable<ScreenDesignFile> files, DateTimeOffset now)
    {
        var number = Versions.Count == 0 ? 1 : Versions.Max(v => v.Number) + 1;
        var version = ScreenDesignVersion.Create(number, entryFile, note, files, now);
        Versions.Add(version);
        UpdatedAt = now;
        return version;
    }

    public void Publish(ScreenDesignVersion version, DateTimeOffset now)
    {
        if (!Versions.Contains(version))
            throw new InvalidOperationException($"Version {version.Number} does not belong to design '{Name}'.");

        PublishedVersionId = version.Id;
        version.MarkPublished(now);
        UpdatedAt = now;
    }

    public void SetDefault(bool isDefault, DateTimeOffset now)
    {
        IsDefault = isDefault;
        UpdatedAt = now;
    }
}
