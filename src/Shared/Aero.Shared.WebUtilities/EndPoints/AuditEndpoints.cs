using Aero.Shared.Application.Persistence;
using Aero.Shared.Contracts.Dtos;
using Aero.Shared.Domain;
using Aero.Shared.Domain.Identity.Audits;
using Aero.Shared.Infrastructure.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Aero.Shared.WebUtilities.EndPoints;

/// <summary>
/// One audited type whose history <c>/api/audits</c> serves. <paramref name="Policy"/> is the policy of the page the type
/// belongs to. <paramref name="IsVisible"/> says whether the caller may reach the record with the given primary key; without
/// it every caller of the policy reads the history of every record.
/// </summary>
public sealed record AuditHistory(Type EntityType, string Policy, Func<HttpContext, string, CancellationToken, Task<bool>>? IsVisible = null);

public static class AuditEndpoints
{
    /// <summary>Serves the history of the listed types only; any other type is not found.</summary>
    public static IEndpointRouteBuilder MapAuditEndpoints(this IEndpointRouteBuilder app, params AuditHistory[] histories)
    {
        var served = histories.ToDictionary(h => h.EntityType.Name, StringComparer.OrdinalIgnoreCase);

        var group = app.MapGroup("/api/audits")
            .RequireAuthorization(Policies.AnyRole);

        group.MapGet("/{entityType}", (string entityType, string pk, HttpContext http, IDataStoreContext db,
                IAuthorizationService authorization, CancellationToken ct) =>
                GetHistory(served.GetValueOrDefault(entityType), entityType, pk, http, db, authorization, ct))
            .WithName("GetAuditHistory")
            .Produces<IReadOnlyList<AuditEntryDto>>()
            .ProducesProblem(403)
            .ProducesProblem(404);

        return app;
    }

    private static async Task<Results<Ok<IReadOnlyList<AuditEntryDto>>, ForbidHttpResult, NotFound<string>>> GetHistory(
        AuditHistory? history,
        string entityType,
        string pk,
        HttpContext http,
        IDataStoreContext db,
        IAuthorizationService authorization,
        CancellationToken ct)
    {
        if (history is null)
            return TypedResults.NotFound($"No audit log configured for entity '{entityType}'.");

        if (!(await authorization.AuthorizeAsync(http.User, history.Policy)).Succeeded)
            return TypedResults.Forbid();

        if (history.IsVisible is not null && !await history.IsVisible(http, pk, ct))
            return TypedResults.NotFound($"No history of '{entityType}' {pk}.");

        // The log types are registered while the model is built.
        var context = (DbContext)db;
        _ = context.Model;
        if (!AuditLogTypeRegistry.TryGet(history.EntityType, out var logType))
            return TypedResults.NotFound($"No audit log configured for entity '{entityType}'.");

        var setMethod = typeof(DbContext)
            .GetMethod(nameof(DbContext.Set), Type.EmptyTypes)!
            .MakeGenericMethod(logType!);

        var queryable = (IQueryable<AuditLogBase>)setMethod.Invoke(context, null)!;

        var entries = await queryable
            .AsNoTracking()
            .Where(l => l.PrimaryKey == pk)
            .OrderByDescending(l => l.Timestamp)
            .Select(l => new AuditEntryDto(l.Id, l.Action, l.Snapshot, l.Timestamp, l.CreatedBy))
            .ToListAsync(ct);

        return TypedResults.Ok<IReadOnlyList<AuditEntryDto>>(entries);
    }
}
