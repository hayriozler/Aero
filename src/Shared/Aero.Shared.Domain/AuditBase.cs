namespace Aero.Shared.Domain;

public abstract class AuditBase<TKey> : IAuditable
{
    public TKey Id { get; private set; } = default!;

    protected void SetId(TKey id) => Id = id;
    public DateTimeOffset CreatedAt { get; private set; }
    public string CreatedBy { get; private set; } = string.Empty;
    public DateTimeOffset? UpdatedAt { get; private set; }
    public string? UpdatedBy { get; private set; }

    public void StampCreated(string user, DateTimeOffset now)
    {
        CreatedBy = user;
        CreatedAt = now;
    }

    public void StampModified(string user, DateTimeOffset now)
    {
        UpdatedBy = user;
        UpdatedAt = now;
    }
}
