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
    private const string _bagReason =
        "Bag messages change bags when they run again, and can undo what newer messages or handheld actions did.";
    private const string _flightReason =
        "Flight updates can overwrite newer flight data, and can wake waiting bag messages, which then change bags.";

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
            .Produces<InboxConfirmationRequiredDto>(409)
            .ProducesProblem(404);

        group.MapPost("/requeue", RequeueMany)
            .WithName("RequeueInboxMessages")
            .AddEndpointFilter<EndPointValidationFilter<RequeueInboxMessagesRequest>>()
            .Produces<InboxRequeueResultDto>()
            .Produces<InboxConfirmationRequiredDto>(409)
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

    private static async Task<Results<Ok<InboxRequeueResultDto>, NotFound, Conflict<string>, Conflict<InboxConfirmationRequiredDto>>> Requeue(
        long id, InboxOperations inbox, HttpContext context, ITenantContext tenant, ILoggerFactory loggers, bool confirm = false,
        CancellationToken ct = default)
    {
        if (await inbox.StatusOfAsync(id, ct) is not { } status)
            return TypedResults.NotFound();

        var result = await RequeueAndLogAsync([id], confirm, inbox, context, tenant, loggers, ct);
        if (result.Unconfirmed.Count > 0)
            return TypedResults.Conflict(ToRefusal(result));
        return result.Requeued.Count == 1
            ? TypedResults.Ok(ToDto(result))
            : TypedResults.Conflict($"Only a dead or expired message can be requeued; this one is {status}.");
    }

    private static async Task<Results<Ok<InboxRequeueResultDto>, Conflict<InboxConfirmationRequiredDto>>> RequeueMany(
        RequeueInboxMessagesRequest request, InboxOperations inbox, HttpContext context, ITenantContext tenant, ILoggerFactory loggers,
        CancellationToken ct)
    {
        var result = await RequeueAndLogAsync(request.Ids, request.Confirm, inbox, context, tenant, loggers, ct);
        return result.Unconfirmed.Count > 0 ? TypedResults.Conflict(ToRefusal(result)) : TypedResults.Ok(ToDto(result));
    }

    // Requeueing is not in the audit tables, so the log says who did it.
    private static async Task<InboxRequeue> RequeueAndLogAsync(IReadOnlyList<long> ids, bool confirmed, InboxOperations inbox,
        HttpContext context, ITenantContext tenant, ILoggerFactory loggers, CancellationToken ct)
    {
        var result = await inbox.RequeueAsync(ids, confirmed, ct);
        if (result.Requeued.Count > 0)
            loggers.CreateLogger(_logCategory).LogInformation("Tenant {TenantId}: {User} requeued {Count} inbox message(s), confirmed {Confirmed}: {Ids}.",
                tenant.TenantId, context.User.FindFirst("unique_name")?.Value ?? context.User.Identity?.Name, result.Requeued.Count,
                confirmed, string.Join(',', result.Requeued));
        return result;
    }

    private static InboxRequeueResultDto ToDto(InboxRequeue result) => new(result.Requeued, result.NotRequeued);

    // Says why for the kinds that are in the request.
    private static InboxConfirmationRequiredDto ToRefusal(InboxRequeue result)
    {
        var reasons = result.Unconfirmed
            .Select(u => InboxOperations.IsFlightUpdate(u.Type) ? _flightReason : _bagReason)
            .Distinct()
            .Order(StringComparer.Ordinal);
        return new($"Nothing was requeued. {string.Join(' ', reasons)} Check, then send the request again with confirm set to true.",
            [.. result.Unconfirmed.Select(u => new InboxUnconfirmedDto(u.Id, u.Type, u.MessageType, u.LaterMessagesApplied))]);
    }

    private static InboxMessageDto ToDto(InboxEntry m) => new(m.Id, m.Source, m.MessageId, m.Type, m.Version, m.OrderingKey,
        m.OccurredAtUtc, m.ReceivedAtUtc, m.Replay, m.Status.ToString(), m.WaitingFor, m.BlocksKey, m.Attempts, m.NextAttemptAtUtc,
        m.ProcessedAtUtc, m.Error, m.LaterMessagesApplied);
}
