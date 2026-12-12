using Aero.TextMessageParser.Application.Services;
using Aero.TextMessageParser.Api.Tenancy;
using Aero.TextMessageParser.Application.Persistence;
using Aero.TextMessageParser.Contracts.Responses;
using Aero.TextMessageParser.Domain;
using Microsoft.EntityFrameworkCore;

namespace Aero.TextMessageParser.Api.Endpoints;

/// <summary>
/// The feed of parsed messages for consumers that apply them. It is served from the bag events: one entry per bag a message
/// named (a BCM has none), in the order they were written. A message that was received again is not in the feed a second
/// time, and neither is an event that was out of order (an older message than one already applied to the bag), except a
/// BPM: it records what happened to a bag, so a late one is delivered with Applied = false.
/// </summary>
internal sealed class ParsedMessageEndpoints : ITenantEndpoints
{
    private const int _defaultLimit = 100;
    private const int _maxLimit = 500;

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/parsedmessages").WithTags("ParsedMessages");

        group.MapGet("/", async (
            ITextMessageParserDbContext db,
            CancellationToken cancellationToken,
            int? limit,
            long? afterId) =>
        {
            var take = Math.Clamp(limit ?? _defaultLimit, 1, _maxLimit);
            var rows = await db.DepartureBaggageEvents
                .AsNoTracking()
                .Where(e => !e.IsConsumed && (e.Applied || e.MessageType == Consts.BPM) && e.Id > (afterId ?? 0))
                .OrderBy(e => e.Id)
                .Take(take)
                .ToListAsync(cancellationToken);
            return Results.Ok(rows.Select(ToResponse).ToList());
        })
        .WithName("GetUnconsumedParsedMessages")
        .WithSummary("Returns parsed baggage events that no consumer has acknowledged yet")
        .WithDescription("One entry per bag a message named, ordered by id, at most 500 per call (default 100). The id is the id of the event. Reading does not change the records; acknowledge them with POST /api/parsedmessages/consumed. Use afterId to page forward without acknowledging.")
        .Produces<List<ParsedMessageResponse>>();

        group.MapPost("/consumed", async (
            ConsumedRequest request,
            ITextMessageParserDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (request.Ids is not { Count: > 0 } || request.Ids.Count > _maxLimit)
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Ids are not valid",
                    detail: $"Send between 1 and {_maxLimit} ids");

            var now = DateTime.UtcNow;
            var ids = request.Ids.Distinct().ToList();
            var updated = await db.DepartureBaggageEvents
                .Where(e => ids.Contains(e.Id) && !e.IsConsumed)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(e => e.IsConsumed, true)
                    .SetProperty(e => e.ConsumedAt, (DateTime?)now),
                    cancellationToken);
            var messageIds = await db.DepartureBaggageEvents
                .Where(e => ids.Contains(e.Id))
                .Select(e => e.TextMessageId)
                .Distinct()
                .ToListAsync(cancellationToken);
            await TextMessageConsumption.CompleteAsync(db, messageIds, now, cancellationToken);
            return Results.Ok(new ConsumedResponse(updated));
        })
        .WithName("AcknowledgeParsedMessages")
        .WithSummary("Marks parsed messages as consumed")
        .WithDescription("Already consumed or unknown ids are ignored. The response tells how many records were changed.")
        .Produces<ConsumedResponse>()
        .ProducesProblem(StatusCodes.Status400BadRequest);
    }

    private static ParsedMessageResponse ToResponse(DepartureBaggageEvent e)
    {
        var data = e.ReadData();
        return new(
            e.Id, e.TextMessageId, e.MessageType, e.AckRequest, e.SourceIndicator, e.SourceAirport,
            e.AirlineCode, e.FlightNumber, e.FlightDate, e.Destination,
            data.AuthorityToLoad, data.AuthorityToTransport, data.BagTagStatus,
            e.TagNumber is null ? [] : [e.TagNumber],
            [.. data.Onwards.Select(o => new ParsedOnwardFlightResponse(o.AirlineCode, o.FlightNumber, o.FlightDate, o.Destination, o.Class))],
            data.Passenger is null
                ? null
                : new ParsedPassengerResponse(data.Passenger.Status, data.Passenger.Name, data.Passenger.SequenceNumber,
                    data.Passenger.SecurityNumber, data.Passenger.Class, data.Passenger.ProfileStatus, data.Passenger.SeatNumber),
            data.Weight is null
                ? null
                : new ParsedBaggageWeightResponse(data.Weight.Indicator, data.Weight.CheckedBagCount, data.Weight.CheckedWeight,
                    data.Weight.UncheckedWeight, data.Weight.Unit, data.Weight.Length, data.Weight.Width, data.Weight.Height,
                    data.Weight.BaggageTypeCode),
            e.CreatedAtUtc,
            data.Inbounds is { Count: > 0 } ? [.. data.Inbounds.Select(i => new ParsedInboundFlightResponse(i.AirlineCode, i.FlightNumber, i.FlightDate, i.Origin, i.Class))] : null,
            e.FlightDay,
            e.EventTimeUtc,
            e.Applied,
            ProcessingResponses.From(data.Processing, data.Tag));
    }
}
