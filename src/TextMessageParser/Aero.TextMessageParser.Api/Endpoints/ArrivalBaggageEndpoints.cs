using Aero.TextMessageParser.Application.Services;
using Aero.TextMessageParser.Api.Tenancy;
using Aero.TextMessageParser.Application.Persistence;
using Aero.TextMessageParser.Contracts.Responses;
using Aero.TextMessageParser.Domain;
using Microsoft.EntityFrameworkCore;

namespace Aero.TextMessageParser.Api.Endpoints;

/// <summary>
/// The feed of arrival (inbound-only) bag events for consumers that apply them, the counterpart of <c>/api/parsedmessages</c> for
/// the departure and transfer side. It works the same way: unconsumed and applied events in id order, afterId to page, a consumed call to
/// acknowledge. An event that was out of order (older than one already applied to the bag) is not in the feed, except a BPM, which is
/// delivered with Applied = false.
/// </summary>
internal sealed class ArrivalBaggageEndpoints : ITenantEndpoints
{
    private const int _defaultLimit = 100;
    private const int _maxLimit = 500;

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/arrivalbaggageevents").WithTags("ArrivalBaggage");

        group.MapGet("/", async (
            ITextMessageParserDbContext db,
            CancellationToken cancellationToken,
            int? limit,
            long? afterId) =>
        {
            var rows = await db.ArrivalBaggageEvents
                .AsNoTracking()
                .Include(e => e.Baggage)
                .Where(e => !e.IsConsumed && (e.Applied || e.MessageType == Consts.BPM) && e.Id > (afterId ?? 0))
                .OrderBy(e => e.Id)
                .Take(Math.Clamp(limit ?? _defaultLimit, 1, _maxLimit))
                .ToListAsync(cancellationToken);
            return Results.Ok(rows.Select(ToResponse).ToList());
        })
        .WithName("GetUnconsumedArrivalBaggageEvents")
        .WithSummary("Returns arrival (inbound-only) bag events that no consumer has acknowledged yet")
        .WithDescription("One entry per bag a BSM, BSM CHG, BSM DEL or BPM named with an .I element and no .F or .O, ordered by id, at most 500 per call (default 100). Reading does not change the records; acknowledge them with POST /api/arrivalbaggageevents/consumed. Use afterId to page forward without acknowledging.")
        .Produces<List<ArrivalBaggageEventResponse>>();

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
            var updated = await db.ArrivalBaggageEvents
                .Where(e => ids.Contains(e.Id) && !e.IsConsumed)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(e => e.IsConsumed, true)
                    .SetProperty(e => e.ConsumedAt, (DateTime?)now),
                    cancellationToken);
            var messageIds = await db.ArrivalBaggageEvents
                .Where(e => ids.Contains(e.Id))
                .Select(e => e.TextMessageId)
                .Distinct()
                .ToListAsync(cancellationToken);
            await TextMessageConsumption.CompleteAsync(db, messageIds, now, cancellationToken);
            return Results.Ok(new ConsumedResponse(updated));
        })
        .WithName("AcknowledgeArrivalBaggageEvents")
        .WithSummary("Marks arrival bag events as consumed")
        .WithDescription("Already consumed or unknown ids are ignored. The response tells how many records were changed.")
        .Produces<ConsumedResponse>()
        .ProducesProblem(StatusCodes.Status400BadRequest);
    }

    private static ArrivalBaggageEventResponse ToResponse(ArrivalBaggageEvent e)
    {
        var data = e.ReadData();
        return new(
            e.Id, e.TextMessageId, e.MessageType, e.EventTimeUtc, e.AckRequest, e.SourceIndicator, e.SourceAirport,
            e.AirlineCode, e.FlightNumber, e.FlightDate, e.Origin, data.Inbounds.LastOrDefault()?.Class, e.TagNumber, data.PnrAddress,
            [.. data.Inbounds.Select(i => new ParsedInboundFlightResponse(i.AirlineCode, i.FlightNumber, i.FlightDate, i.Origin, i.Class))],
            data.Passenger is null
                ? null
                : new ParsedPassengerResponse(data.Passenger.Status, data.Passenger.Name, data.Passenger.SequenceNumber,
                    data.Passenger.SecurityNumber, data.Passenger.Class, data.Passenger.ProfileStatus, data.Passenger.SeatNumber),
            data.Weight is null
                ? null
                : new ParsedBaggageWeightResponse(data.Weight.Indicator, data.Weight.CheckedBagCount, data.Weight.CheckedWeight,
                    data.Weight.UncheckedWeight, data.Weight.Unit, data.Weight.Length, data.Weight.Width, data.Weight.Height,
                    data.Weight.BaggageTypeCode),
            e.CreatedAtUtc, e.FlightDay, e.Applied,
            ProcessingResponses.From(data.Processing, data.Tag));
    }
}
