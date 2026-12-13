using System.Collections.Concurrent;
namespace Aero.Shared.Infrastructure.Extensions;

// The registries are filled while EF models are built, which can happen while another context is saving.
public static class AuditLogTypeRegistry
{
    private static readonly ConcurrentDictionary<Type, Type> _map = new();

    internal static void Register(Type entityType, Type logType) =>
        _map[entityType] = logType;

    public static bool TryGet(Type entityType, out Type? logType) =>
        _map.TryGetValue(entityType, out logType);

}
