using Aero.Shared.Domain;
using Aero.Shared.Infrastructure.Extensions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using System.Linq.Expressions;
using System.Security.Claims;
using System.Text.Json;

namespace Aero.Shared.Infrastructure.Interceptors;

public sealed class AuditInterceptor(IHttpContextAccessor httpContextAccessor, TimeProvider timeProvider)
    : SaveChangesInterceptor
{
    private const string _redacted = "***";

    private bool _writingAudit;
    private readonly List<PendingAudit> _pending = [];

    private static readonly Lazy<Dictionary<Type, Func<AuditLogBase>>> _auditFactoriesLazy =
        new(BuildFactories, LazyThreadSafetyMode.ExecutionAndPublication);

    private static Dictionary<Type, Func<AuditLogBase>> BuildFactories() =>
        AuditLogTypeRegistry.All
            .ToDictionary(
                kv => kv.Key,
                kv => Expression.Lambda<Func<AuditLogBase>>(Expression.New(kv.Value)).Compile());

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        if (eventData.Context is not null)
            CaptureChanges(eventData.Context);

        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData,
        InterceptionResult<int> result)
    {
        if (eventData.Context is not null)
            CaptureChanges(eventData.Context);

        return base.SavingChanges(eventData, result);
    }

    private void CaptureChanges(DbContext context)
    {
        if (_writingAudit)
            return;

        _pending.Clear();
        var now = timeProvider.GetUtcNow();
        var username = ResolveUser();

        foreach (var entry in context.ChangeTracker.Entries())
        {
            if (entry.State == EntityState.Added)
                ApplyCreate(entry.Entity, username, now);
            if (entry.State is EntityState.Modified or EntityState.Deleted)
                ApplyUpdate(entry.Entity, username, now);

            if (entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted
                && _auditFactoriesLazy.Value.ContainsKey(entry.Entity.GetType()))
            {
                _pending.Add(new PendingAudit(entry));
            }
        }
    }

    public override async ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData,
        int result,
        CancellationToken cancellationToken = default)
    {
        if (_writingAudit || _pending.Count == 0 || eventData.Context is null)
            return await base.SavedChangesAsync(eventData, result, cancellationToken);

        var username = ResolveUser();
        var auditLogs = BuildAuditLogs(_pending, username, eventData.Context, timeProvider.GetUtcNow().UtcDateTime);

        _writingAudit = true;
        try
        {
            foreach (var log in auditLogs)
                eventData.Context.Add(log);

            await eventData.Context.SaveChangesAsync(CancellationToken.None);
        }
        finally
        {
            _writingAudit = false;
            _pending.Clear();
        }

        return await base.SavedChangesAsync(eventData, result, cancellationToken);
    }

    private static long? ResolveFlightId(object entity)
    {
        var type = entity.GetType();
        return (long?)(type.GetProperty("FlightId") ?? type.GetProperty("ArrivalFlightId"))?.GetValue(entity)
            ?? (long?)type.GetProperty("DepartureFlightId")?.GetValue(entity);
    }

    private static List<AuditLogBase> BuildAuditLogs(
        List<PendingAudit> pending, string createdBy, DbContext context, DateTime now)
    {
        var logs = new List<AuditLogBase>(pending.Count * 2);

        foreach (var p in pending)
        {
            if (_auditFactoriesLazy.Value.TryGetValue(p.EntityType, out var factory))
            {
                var log = factory();
                log.Action = p.State.ToString();
                log.Timestamp = now;
                log.CreatedBy = createdBy;

                var keyValues = p.State == EntityState.Added
                    ? ResolveCurrentKey(context, p.EntityRef)
                    : p.KeyValues;

                log.PrimaryKey = JsonSerializer.Serialize(keyValues);
                log.Snapshot = BuildSnapshot(p, context);
                if (log is IFlightResourceAudit resourceAudit)
                {
                    resourceAudit.FlightId = ResolveFlightId(p.EntityRef);
                    resourceAudit.ResourceCode = p.EntityRef.GetType().GetProperty("Code")?.GetValue(p.EntityRef) as string;
                    log.Snapshot = WithResourceIdentity(log.Snapshot, keyValues.GetValueOrDefault("Id"), resourceAudit.ResourceCode);
                }

                logs.Add(log);
            }

            if (CrossAuditRegistry.TryGet(p.EntityType, out var rule))
            {
                var crossAction = p.State switch
                {
                    EntityState.Added => rule.ActionPrefix + "Added",
                    EntityState.Modified => rule.ActionPrefix + "Modified",
                    EntityState.Deleted => rule.ActionPrefix + "Removed",
                    _ => null
                };
                if (crossAction is null) continue;

                var crossLog = (AuditLogBase)Activator.CreateInstance(rule.TargetLogType)!;
                crossLog.Action = crossAction;
                crossLog.Timestamp = now;
                crossLog.CreatedBy = createdBy;
                crossLog.PrimaryKey = rule.ExtractTargetKey(p.EntityRef);
                crossLog.Snapshot = BuildSnapshot(p, context);

                logs.Add(crossLog);
            }
        }

        return logs;
    }

    private static string BuildSnapshot(PendingAudit p, DbContext context) =>
        p.State switch
        {
            EntityState.Added => JsonSerializer.Serialize(ResolveCurrentValues(context, p.EntityRef)),
            EntityState.Deleted => JsonSerializer.Serialize(p.OriginalValues
                .ToDictionary(
                    kv => AuditDisplayNameRegistry.Resolve(p.EntityType, kv.Key),
                    kv => AuditDisplayNameRegistry.IsRedacted(p.EntityRef, kv.Key) ? _redacted : ForDisplay(kv.Value))),
            EntityState.Modified => BuildModifiedSnapshot(p),
            _ => "{}"
        };

    // Resource audit rows always start with the resource Id and Code, also when only a time changed.
    // When the code itself changed, "Code" keeps its { old, new } entry.
    private static string WithResourceIdentity(string snapshot, object? resourceId, string? resourceCode)
    {
        var values = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(snapshot) ?? [];
        var result = new Dictionary<string, object?>
        {
            ["Id"] = resourceId,
            ["Code"] = values.TryGetValue("Code", out var codeEntry) ? codeEntry : resourceCode,
        };
        foreach (var (key, value) in values)
            result.TryAdd(key, value);
        return JsonSerializer.Serialize(result);
    }

    private static string BuildModifiedSnapshot(PendingAudit p)
    {
        var changes = new Dictionary<string, object?>();

        foreach (var prop in p.CurrentValues.Keys)
        {
            if (!p.OriginalValues.TryGetValue(prop, out var oldVal)) continue;

            var newVal = p.CurrentValues[prop];
            if (Equals(oldVal, newVal)) continue;

            var displayKey = AuditDisplayNameRegistry.Resolve(p.EntityType, prop);
            changes[displayKey] = AuditDisplayNameRegistry.IsRedacted(p.EntityRef, prop)
                ? new { old = (object?)_redacted, @new = (object?)_redacted }
                : new { old = ForDisplay(oldVal), @new = ForDisplay(newVal) };
        }

        return JsonSerializer.Serialize(changes);
    }

    private static object? ForDisplay(object? value) => value switch
    {
        Enum e => e.ToString(),
        _ => value,
    };

    private static Dictionary<string, object?> ResolveCurrentKey(DbContext context, object entity)
    {
        var entry = context.Entry(entity);
        return entry.Metadata.FindPrimaryKey()?.Properties
            .ToDictionary(p => p.Name, p => entry.CurrentValues[p])
            ?? [];
    }

    private static Dictionary<string, object?> ResolveCurrentValues(DbContext context, object entity)
    {
        var entry = context.Entry(entity);
        var entityType = entity.GetType();
        return entry.CurrentValues.Properties
            .Where(p => !AuditDisplayNameRegistry.IsIgnored(entityType, p.Name))
            .ToDictionary(
                p => AuditDisplayNameRegistry.Resolve(entityType, p.Name),
                p => AuditDisplayNameRegistry.IsRedacted(entity, p.Name) ? _redacted : ForDisplay(entry.CurrentValues[p]));
    }

    private static void ApplyCreate(object entity, string username, DateTimeOffset now)
    {
        if (entity is AuditBase<long> l) l.SetOnCreate(username, now);
        else if (entity is AuditBase<int> i) i.SetOnCreate(username, now);
        else if (entity is AuditBase<string> s) s.SetOnCreate(username, now);
    }

    private static void ApplyUpdate(object entity, string username, DateTimeOffset now)
    {
        if (entity is AuditBase<long> l) l.SetOnUpdate(username, now);
        else if (entity is AuditBase<int> i) i.SetOnUpdate(username, now);
        else if (entity is AuditBase<string> s) s.SetOnUpdate(username, now);
    }

    private string ResolveUser() =>
        httpContextAccessor.HttpContext?.User.FindFirst(ClaimTypes.Name)?.Value
        ?? httpContextAccessor.HttpContext?.User.FindFirst("unique_name")?.Value
        ?? "system";

    private sealed class PendingAudit
    {
        private static readonly HashSet<string> _auditBaseProps =
            ["Id", "CreatedAt", "CreatedBy", "UpdatedAt", "UpdatedBy"];

        public Type EntityType { get; }
        public EntityState State { get; }
        public object EntityRef { get; }
        public Dictionary<string, object?> KeyValues { get; }
        public Dictionary<string, object?> OriginalValues { get; }
        public Dictionary<string, object?> CurrentValues { get; }

        public PendingAudit(Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry entry)
        {
            EntityType = entry.Entity.GetType();
            State = entry.State;
            EntityRef = entry.Entity;

            KeyValues = entry.Metadata.FindPrimaryKey()?.Properties
                .ToDictionary(p => p.Name, p => entry.CurrentValues[p])
                ?? [];

            OriginalValues = entry.OriginalValues.Properties
                .Where(p => !_auditBaseProps.Contains(p.Name)
                         && !AuditDisplayNameRegistry.IsIgnored(EntityType, p.Name))
                .ToDictionary(p => p.Name, p => entry.OriginalValues[p]);

            CurrentValues = entry.State == EntityState.Deleted
                ? OriginalValues
                : entry.CurrentValues.Properties
                    .Where(p => !_auditBaseProps.Contains(p.Name)
                             && !AuditDisplayNameRegistry.IsIgnored(EntityType, p.Name))
                    .ToDictionary(p => p.Name, p => entry.CurrentValues[p]);
        }
    }
}
