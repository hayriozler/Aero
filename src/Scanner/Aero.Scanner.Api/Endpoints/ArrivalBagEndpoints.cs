using Aero.Scanner.Api.Extensions;
using Aero.Scanner.Application.Interfaces;
using Aero.Scanner.Application.Mapping;
using Aero.Scanner.Application.Scans;
using Aero.Scanner.Application.Tracking;
using Aero.Scanner.Contracts.Consts;
using Aero.Scanner.Contracts.Dtos;
using Aero.Scanner.Contracts.Requests;
using Aero.Scanner.Domain.Aggregates.Bags;
using Aero.Scanner.Domain.Aggregates.Tracking;
using Aero.Shared.Contracts.Messaging;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using System.Globalization;

namespace Aero.Scanner.Api.Endpoints;

public static class ArrivalBagEndpoints
{
    // Maximum rows a tag search returns; a real tag matches a handful of flights at most.
    private const int _maxSearchRows = 100;

    public static IEndpointRouteBuilder MapArrivalBagEndpoints(this IEndpointRouteBuilder app)
    {
        var bags = app.MapGroup("/api/arrival/bags").RequireAuthorization();

        bags.MapGet("/search", SearchBags)
            .WithName("SearchArrivalBagsByTag")
            .Produces<IReadOnlyList<ArrivalBagSearchResultDto>>()
            .ProducesProblem(400);

        bags.MapPost("/{id:long}/unload", UnloadBag)
            .RequireAuthorization(ScannerPolicies.AnyRole)
            .WithName("UnloadArrivalBag")
            .Produces<ArrivalBagSearchResultDto>()
            .ProducesProblem(404)
            .ProducesProblem(409);

        return app;
    }

    private static async Task<Results<Ok<IReadOnlyList<ArrivalBagSearchResultDto>>, BadRequest<string>>> SearchBags(
        string tagNumber,
        IScannerDbContext db,
        HttpContext ctx,
        int? flightId = null,
        CancellationToken ct = default)
    {
        var tag = tagNumber?.Trim();
        if (string.IsNullOrEmpty(tag))
            return TypedResults.BadRequest("Bag tag number is required.");

        var query = db.ArrivalBagSet
            .OwnedBy(ctx.GetCompanyScope())
            .Where(b => b.TagNumber == tag && !b.IsDeleted);
        if (flightId is > 0)
            query = query.Where(b => b.FlightPassenger.FlightId == flightId);

        var rows = await query
            .OrderByDescending(b => b.FlightPassenger.Flight.ScheduledDateTime)
            .Take(_maxSearchRows)
            .Select(b => new ArrivalBagSearchResultDto(
                b.Id, b.TagNumber, b.FlightPassenger.PassengerName, b.FlightPassenger.FlightId,
                b.FlightPassenger.Flight.AirlineCode, b.FlightPassenger.Flight.FlightNumber,
                b.FlightPassenger.Flight.FlightIataDate, b.FlightPassenger.Flight.OriginAirport,
                b.ArrivalBaggageStatus.ToContract(), b.CheckedWeight, b.Class.ToContract()))
            .ToListAsync(ct);

        return TypedResults.Ok<IReadOnlyList<ArrivalBagSearchResultDto>>(rows);
    }

    private static Task<Results<Ok<ArrivalBagSearchResultDto>, NotFound, Conflict<string>>> UnloadBag(
        long id, UnloadBagRequest request, IScannerDbContext db, TrackingRecorder recorder, ScanReceipts receipts, HttpContext ctx,
        CancellationToken ct) =>
        DepartureBagEndpoints.OnceAsync(receipts, ctx, request.ScanId, request.DeviceId, MessageTypes.ScanUnload,
            string.Create(CultureInfo.InvariantCulture, $"arrival:{id}"), new { id, request.FlightId },
            () => ApplyUnload(id, request, db, recorder, ctx, ct),
            async Task<Results<Ok<ArrivalBagSearchResultDto>, NotFound, Conflict<string>>> () => await FindOwnedBagAsync(db, ctx, id, ct) is { } bag
                ? TypedResults.Ok(ToSearchResult(bag))
                : TypedResults.NotFound(),
            () => TypedResults.Conflict(DepartureBagEndpoints.ScanIdUsedElsewhere), ct);

    private static async Task<Results<Ok<ArrivalBagSearchResultDto>, NotFound, Conflict<string>>> ApplyUnload(
        long id, UnloadBagRequest request, IScannerDbContext db, TrackingRecorder recorder, HttpContext ctx, CancellationToken ct)
    {
        var bag = await FindOwnedBagAsync(db, ctx, id, ct);
        if (bag is null) return TypedResults.NotFound();
        if (request.FlightId is > 0 && bag.FlightPassenger.FlightId != request.FlightId)
            return TypedResults.Conflict($"Bag {bag.TagNumber} does not belong to this flight.");
        if (!bag.CanUnload)
            return TypedResults.Conflict($"Bag {bag.TagNumber} is {bag.ArrivalBaggageStatus} and cannot be unloaded.");

        var hhtId = await DepartureBagEndpoints.FindHhtIdAsync(db, request.DeviceId, ct);
        bag.Unload(hhtId, DepartureBagEndpoints.UserName(ctx));
        await recorder.RecordAsync(
            TrackingFact.Of(bag, bag.FlightPassenger.Flight, TrackingSource.Scan, TrackingEventType.UnloadedFromAircraft) with
            {
                HandheldTerminalId = bag.HhtId,
                UserName = bag.UserName
            }, ct);
        await db.SaveChangesAsync(ct);

        return TypedResults.Ok(ToSearchResult(bag));
    }

    private static Task<ArrivalBag?> FindOwnedBagAsync(IScannerDbContext db, HttpContext ctx, long id, CancellationToken ct) =>
        db.ArrivalBagSet
            .OwnedBy(ctx.GetCompanyScope())
            .Include(b => b.FlightPassenger).ThenInclude(p => p.Flight)
            .FirstOrDefaultAsync(b => b.Id == id, ct);

    private static ArrivalBagSearchResultDto ToSearchResult(ArrivalBag bag) => new(
        bag.Id, bag.TagNumber, bag.FlightPassenger.PassengerName, bag.FlightPassenger.FlightId,
        bag.FlightPassenger.Flight.AirlineCode, bag.FlightPassenger.Flight.FlightNumber,
        bag.FlightPassenger.Flight.FlightIataDate, bag.FlightPassenger.Flight.OriginAirport,
        bag.ArrivalBaggageStatus.ToContract(), bag.CheckedWeight, bag.Class.ToContract());
}
