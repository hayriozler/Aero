namespace Aero.Shared.Domain.Tenancy;

public sealed class Tenant
{
    public string Id { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public bool IsActive { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? UpdatedAt { get; private set; }

    private Tenant() { }

    public static Tenant Create(string id, string name, DateTimeOffset now)
        => new()
        {
            Id = id,
            Name = name,
            IsActive = true,
            CreatedAt = now,
            UpdatedAt = now
        };

    public void Update(bool isActive, DateTimeOffset now)
    {
        IsActive = isActive;
        UpdatedAt = now;
    }
}

