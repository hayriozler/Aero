using Aero.Scanner.Application.Inbox;
using Aero.Scanner.Contracts.Consts;
using Aero.Scanner.Contracts.Dtos;
using Aero.Scanner.Contracts.Requests;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Messaging;
using Aero.Shared.WebUtilities.Validations;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Aero.Scanner.Api.Endpoints;

/// <summary>
/// The inbox of the caller's tenant for an operator: what is open or stuck, and putting dead and expired messages back.
/// No response carries a payload.
/// </summary>
public static class InboxEndpoints
{
    private const int _defaultLimit = 100;
    private const int _maxLimit = 500;
    private const string _logCategory = "Aero.Scanner.Api.Inbox";

    public static IEndpointRouteBuilder MapInboxEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/inbox")
            .RequireAuthorization(ScannerPolicies.AirportOperator);

        group.MapGet("/summary", GetSummary)
            .WithName("GetInboxSummary")
            .Produces<InboxSummaryDto>();

        group.MapGet("/messages", GetMessages)
            .WithName("GetInboxMessages")
            .Produces<IReadOnlyList<InboxMessageDto>>()
            .ProducesValidationProblem();

        group.MapPost("/messages/{id:long}/requeue", Requeue)
            .WithName("RequeueInboxMessage")
            .Produces<InboxRequeueResultDto>()
            .ProducesProblem(404)
            .ProducesProblem(409);

        group.MapPost("/requeue", RequeueMany)
            .WithName("RequeueInboxMessages")
            .AddEndpointFilter<EndPointValidationFilter<RequeueInboxMessagesRequest>>()
            .Produces<InboxRequeueResultDto>()
            .ProducesValidationProblem();

        return app;
    }

    private static async Task<Ok<InboxSummaryDto>> GetSummary(InboxOperations inbox, TimeProvider clock, CancellationToken ct)
    {
        var counts = (await inbox.CountAsync(ct)).ToDictionary(c => c.Status);
        var now = clock.GetUtcNow();
        return TypedResults.Ok(new InboxSummaryDto([.. Enum.GetValues<InboxStatus>().Select(status =>
            counts.TryGetValue(status, out var c)
                ? new InboxStatusDto(status.ToString(), c.Count, c.OldestReceivedAtUtc,
                    Math.Max(0, (long)(now - c.OldestReceivedAtUtc).TotalSeconds))
                : new InboxStatusDto(status.ToString(), 0, null, null))]));
    }

    private static async Task<Results<Ok<IReadOnlyList<InboxMessageDto>>, ValidationProblem>> GetMessages(
        InboxOperations inbox, string? status = null, string? source = null, string? type = null, long afterId = 0,
        int limit = _defaultLimit, CancellationToken ct = default)
    {
        // Names only: Enum.TryParse would also take any number.
        var name = Enum.GetNames<InboxStatus>().FirstOrDefault(n => string.Equals(n, status, StringComparison.OrdinalIgnoreCase));
        if (name is null)
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["status"] = [$"One of: {string.Join(", ", Enum.GetNames<InboxStatus>())}."]
            });

        var entries = await inbox.ListAsync(Enum.Parse<InboxStatus>(name), source, type, afterId, Math.Clamp(limit, 1, _maxLimit), ct);
        return TypedResults.Ok<IReadOnlyList<InboxMessageDto>>([.. entries.Select(ToDto)]);
    }

    private static async Task<Results<Ok<InboxRequeueResultDto>, NotFound, Conflict<string>>> Requeue(
        long id, InboxOperations inbox, HttpContext context, ITenantContext tenant, ILoggerFactory loggers, CancellationToken ct)
    {
        if (await inbox.StatusOfAsync(id, ct) is not { } status)
            return TypedResults.NotFound();

        var result = await RequeueAndLogAsync([id], inbox, context, tenant, loggers, ct);
        return result.Requeued.Count == 1
            ? TypedResults.Ok(result)
            : TypedResults.Conflict($"Only a dead or expired message can be requeued; this one is {status}.");
    }

    private static async Task<Ok<InboxRequeueResultDto>> RequeueMany(
        RequeueInboxMessagesRequest request, InboxOperations inbox, HttpContext context, ITenantContext tenant, ILoggerFactory loggers,
        CancellationToken ct) =>
        TypedResults.Ok(await RequeueAndLogAsync(request.Ids, inbox, context, tenant, loggers, ct));

    // Requeueing is not in the audit tables, so the log says who did it.
    private static async Task<InboxRequeueResultDto> RequeueAndLogAsync(IReadOnlyList<long> ids, InboxOperations inbox,
        HttpContext context, ITenantContext tenant, ILoggerFactory loggers, CancellationToken ct)
    {
        var result = await inbox.RequeueAsync(ids, ct);
        if (result.Requeued.Count > 0)
            loggers.CreateLogger(_logCategory).LogInformation("Tenant {TenantId}: {User} requeued {Count} inbox message(s): {Ids}.",
                tenant.TenantId, context.User.FindFirst("unique_name")?.Value ?? context.User.Identity?.Name, result.Requeued.Count,
                string.Join(',', result.Requeued));
        return new InboxRequeueResultDto(result.Requeued, result.NotRequeued);
    }

    private static InboxMessageDto ToDto(InboxEntry m) => new(m.Id, m.Source, m.MessageId, m.Type, m.Version, m.OrderingKey,
        m.OccurredAtUtc, m.ReceivedAtUtc, m.Replay, m.Status.ToString(), m.WaitingFor, m.BlocksKey, m.Attempts, m.NextAttemptAtUtc,
        m.ProcessedAtUtc, m.Error, m.LaterMessagesApplied);
}
