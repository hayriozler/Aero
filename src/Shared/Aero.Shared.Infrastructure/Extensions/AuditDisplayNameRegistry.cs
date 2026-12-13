using System.Collections.Concurrent;
using System.Text.RegularExpressions;

namespace Aero.Shared.Infrastructure.Extensions;

internal static class AuditDisplayNameRegistry
{
    private static readonly ConcurrentDictionary<(Type, string), string> _displayNames = new();
    private static readonly ConcurrentDictionary<(Type, string), bool> _ignored = new();
    private static readonly ConcurrentDictionary<(Type, string), Func<object, bool>> _redacted = new();

    internal static void Register(Type entityType, string propertyName, string displayName) =>
        _displayNames[(entityType, propertyName)] = displayName;

    internal static void RegisterIgnore(Type entityType, string propertyName) =>
        _ignored[(entityType, propertyName)] = true;

    internal static void RegisterRedaction(Type entityType, string propertyName, Func<object, bool> when) =>
        _redacted[(entityType, propertyName)] = when;

    // Whether the value this entity holds in the property must stay out of its history.
    internal static bool IsRedacted(object entity, string propertyName) =>
        _redacted.TryGetValue((entity.GetType(), propertyName), out var when) && when(entity);

    internal static string Resolve(Type entityType, string propertyName) =>
        _displayNames.TryGetValue((entityType, propertyName), out var name)
            ? name
            : SplitPascalCase(propertyName);

    internal static bool IsIgnored(Type entityType, string propertyName) =>
        _ignored.ContainsKey((entityType, propertyName));

    private static string SplitPascalCase(string name) =>
        Regex.Replace(name, "(?<=[a-z])([A-Z])|(?<=[A-Z])([A-Z][a-z])", " $1$2").Trim();
}
