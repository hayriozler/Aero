using Aero.TextMessageParser.Application.Services;
using Aero.TextMessageParser.Api.Tenancy;
using Aero.TextMessageParser.Application.Persistence;
using Aero.TextMessageParser.Contracts.Responses;
using Aero.TextMessageParser.Domain;
using Microsoft.EntityFrameworkCore;

namespace Aero.TextMessageParser.Api.Endpoints;

/// <summary>
/// The flights the BCM messages opened or closed, and the feed of flight events for consumers that apply them. The feed works like
/// the one of parsed messages: unconsumed and applied events in id order, afterId to page, a consumed call to acknowledge.
/// </summary>
internal sealed class ParsedFlightEndpoints : ITenantEndpoints
{
    private const int _defaultLimit = 100;
    private const int _maxLimit = 500;

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/parsedflights", async (
            ITextMessageParserDbContext db,
            CancellationToken cancellationToken,
            string? airline,
            string? flightNumber,
            string? date,
            string? airport,
            string? destination,
            string? state,
            int? limit,
            long? afterId) =>
        {
            var query = db.ParsedDepartureFlights.AsNoTracking().Include(f => f.Destinations).Where(f => f.Id > (afterId ?? 0));
            if (!string.IsNullOrWhiteSpace(airline)) query = query.Where(f => f.AirlineCode == airline.ToUpper());
            if (!string.IsNullOrWhiteSpace(flightNumber)) query = query.Where(f => f.FlightNumber == flightNumber);
            if (!string.IsNullOrWhiteSpace(date)) query = query.Where(f => f.FlightDate == date.ToUpper());
            if (!string.IsNullOrWhiteSpace(airport)) query = query.Where(f => f.Airport == airport.ToUpper());
            if (!string.IsNullOrWhiteSpace(destination)) query = query.Where(f => f.Destinations.Any(d => d.Airport == destination.ToUpper()));
            if (!string.IsNullOrWhiteSpace(state)) query = query.Where(f => f.State == state.ToUpper());

            var rows = await query.OrderBy(f => f.Id).Take(Math.Clamp(limit ?? _defaultLimit, 1, _maxLimit)).ToListAsync(cancellationToken);
            return Results.Ok(rows.Select(f => new ParsedFlightResponse(f.Id, f.AirlineCode, f.FlightNumber, f.FlightDate, f.Airport,
                f.NextDestination, f.FinalDestination, DestinationsOf(f), f.State, f.StateChangedAtUtc, f.OpenedAtUtc, f.ClosedAtUtc, f.LastTextMessageId, f.UpdatedAtUtc, f.FlightDay)).ToList());
        })
        .WithTags("ParsedDepartureFlights")
        .WithName("GetParsedFlights")
        .WithSummary("Returns the flights opened or closed by BCM FOM and FCM messages")
        .WithDescription("Current state (OPEN or CLOSED) per airline, flight number, date and airport, ordered by id, at most 500 per call (default 100). A flight has a list of destinations (first seen first); NextDestination is the first and FinalDestination the last. Filter with airline, flightNumber, date (for example 12NOV), airport, destination (any of the flight's destinations) and state.")
        .Produces<List<ParsedFlightResponse>>();

        var events = app.MapGroup("/api/flightevents").WithTags("ParsedDepartureFlights");

        events.MapGet("/", async (
            ITextMessageParserDbContext db,
            CancellationToken cancellationToken,
            int? limit,
            long? afterId) =>
        {
            var rows = await db.DepartureFlightEvents
                .AsNoTracking()
                .Include(e => e.Flight).ThenInclude(f => f!.Destinations)
                .Where(e => !e.IsConsumed && e.Applied && e.Id > (afterId ?? 0))
                .OrderBy(e => e.Id)
                .Take(Math.Clamp(limit ?? _defaultLimit, 1, _maxLimit))
                .ToListAsync(cancellationToken);
            return Results.Ok(rows.Select(ToResponse).ToList());
        })
        .WithName("GetUnconsumedFlightEvents")
        .WithSummary("Returns flight events (BCM FOM, FCM, DBM) that no consumer has acknowledged yet")
        .WithDescription("Ordered by id, at most 500 per call (default 100). Reading does not change the records; acknowledge them with POST /api/flightevents/consumed. Use afterId to page forward without acknowledging. An event that was out of order (older than one already applied to the flight) is not in the feed.")
        .Produces<List<FlightEventResponse>>();

        events.MapPost("/consumed", async (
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
            var updated = await db.DepartureFlightEvents
                .Where(e => ids.Contains(e.Id) && !e.IsConsumed)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(e => e.IsConsumed, true)
                    .SetProperty(e => e.ConsumedAt, (DateTime?)now),
                    cancellationToken);
            var messageIds = await db.DepartureFlightEvents
                .Where(e => ids.Contains(e.Id))
                .Select(e => e.TextMessageId)
                .Distinct()
                .ToListAsync(cancellationToken);
            await TextMessageConsumption.CompleteAsync(db, messageIds, now, cancellationToken);
            return Results.Ok(new ConsumedResponse(updated));
        })
        .WithName("AcknowledgeFlightEvents")
        .WithSummary("Marks flight events as consumed")
        .WithDescription("Already consumed or unknown ids are ignored. The response tells how many records were changed.")
        .Produces<ConsumedResponse>()
        .ProducesProblem(StatusCodes.Status400BadRequest);
    }

    private static FlightEventResponse ToResponse(DepartureFlightEvent e) =>
        new(e.Id, e.TextMessageId, e.MessageType, e.EventTimeUtc, e.AckRequest, e.SourceIndicator, e.AirlineCode,
            e.FlightNumber, e.FlightDate, e.Airport, e.Destination,
            e.Flight?.NextDestination, e.Flight?.FinalDestination, e.Flight is null ? (e.Destination is null ? [] : [e.Destination]) : DestinationsOf(e.Flight), e.CreatedAtUtc, e.FlightDay);

    private static IReadOnlyList<string> DestinationsOf(ParsedDepartureFlight f) => [.. f.Destinations.OrderBy(d => d.Sequence).Select(d => d.Airport)];
}
