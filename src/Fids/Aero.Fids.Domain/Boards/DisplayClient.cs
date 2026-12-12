namespace Aero.Fids.Domain.Boards;

public sealed class DisplayClient
{
    public long Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string Type { get; private set; } = string.Empty;
    public string? ResourceCode { get; private set; }
    public string? Location { get; private set; }
    // How many screens show this client's list side by side: 1 is a single screen, more is a bank, where each
    // screen connects with its position (screen=1..ScreenCount) and shows its slice of one long list.
    public int ScreenCount { get; private set; } = 1;

    public bool IsBank => ScreenCount > 1;
    // The tenant's screen design this client shows; null uses the tenant's default design for its type,
    // or the standard design when the tenant has none.
    public long? ScreenDesignId { get; private set; }
    // The language of this client's screens (the code of a ScreenLanguage), which rotation does not change;
    // null uses the tenant's default language, or the rotation.
    public string? Language { get; private set; }
    public bool IsActive { get; private set; } = true;
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? UpdatedAt { get; private set; }

    private DisplayClient() { }

    public static DisplayClient Create(
        string name, string type, string? resourceCode, string? location, int screenCount, DateTimeOffset now) => new()
        {
            Name = name,
            Type = type,
            ResourceCode = resourceCode,
            Location = location,
            ScreenCount = Math.Max(1, screenCount),
            IsActive = true,
            CreatedAt = now,
        };

    public void Update(
        string name, string type, string? resourceCode, string? location, int screenCount, bool isActive, DateTimeOffset now)
    {
        Name = name;
        Type = type;
        ResourceCode = resourceCode;
        Location = location;
        ScreenCount = Math.Max(1, screenCount);
        IsActive = isActive;
        UpdatedAt = now;
    }

    public void UseLanguage(string? language, DateTimeOffset now)
    {
        Language = language;
        UpdatedAt = now;
    }

    public void UseScreenDesign(long? screenDesignId, DateTimeOffset now)
    {
        ScreenDesignId = screenDesignId;
        UpdatedAt = now;
    }
}
