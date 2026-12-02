using Aero.Shared.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using System.Reflection;

namespace Aero.Flight.Migrations;

internal sealed class SeedAuditInterceptor : SaveChangesInterceptor
{
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        if (eventData.Context is null)
            return base.SavingChangesAsync(eventData, result, cancellationToken);

        var now = DateTimeOffset.UtcNow;

        foreach (var entry in eventData.Context.ChangeTracker.Entries())
        {
            if (entry.State != EntityState.Added) continue;
            SetAudit(entry.Entity, now);
        }

        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private static void SetAudit(object entity, DateTimeOffset now)
    {
        var type = entity.GetType();

        while (type != null && type != typeof(object))
        {
            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(AuditBase<>))
            {
                var method = type.GetMethod("SetOnCreate", BindingFlags.Instance | BindingFlags.Public);
                method?.Invoke(entity, ["seed", now]);
                return;
            }
            type = type.BaseType;
        }
    }
}
