using Aero.Shared.Domain;

namespace Aero.Scanner.Domain.Aggregates.Settings;

public sealed class SystemConfiguration : AuditableEntity
{
    public string Key { get; private set; } = string.Empty;
    public string Value { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    public static SystemConfiguration Create(string key, string value, string? description = null) => new()
    {
        Key = key,
        Value = value,
        Description = description
    };

    public void Update(string? value, string? description = null)
    {
        if (!string.IsNullOrEmpty(value))
            Value = value;
        Description = description;
    }
}
