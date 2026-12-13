namespace Aero.Shared.Domain;

public abstract class AuditableEntity<T> : Entity<T>, IAuditable
{
    public DateTime CreatedAt { get; set; }
    public string CreatedBy { get; set; } = string.Empty;
    public DateTime UpdatedAt { get; set; }
    public string UpdatedBy { get; set; } = string.Empty;

    public void StampCreated(string user, DateTimeOffset now)
    {
        CreatedBy = UpdatedBy = user;
        CreatedAt = UpdatedAt = now.UtcDateTime;
    }

    public void StampModified(string user, DateTimeOffset now)
    {
        UpdatedBy = user;
        UpdatedAt = now.UtcDateTime;
    }
}

public abstract class AuditableEntity : Entity, IAuditable
{
    public DateTime CreatedAt { get; set; }
    public string CreatedBy { get; set; } = string.Empty;
    public DateTime UpdatedAt { get; set; }
    public string UpdatedBy { get; set; } = string.Empty;

    public void StampCreated(string user, DateTimeOffset now)
    {
        CreatedBy = UpdatedBy = user;
        CreatedAt = UpdatedAt = now.UtcDateTime;
    }

    public void StampModified(string user, DateTimeOffset now)
    {
        UpdatedBy = user;
        UpdatedAt = now.UtcDateTime;
    }
}
