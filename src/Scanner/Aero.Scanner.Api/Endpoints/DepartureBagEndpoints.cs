using Aero.Scanner.Api.Extensions;
using Aero.Scanner.Application.Mapping;
using Aero.Scanner.Application.Interfaces;
using Aero.Scanner.Contracts.Dtos;
using Aero.Scanner.Domain.Aggregates.Bags;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Aero.Scanner.Api.Endpoints;

public static class DepartureBagEndpoints
{
    public static IEndpointRouteBuilder MapDepartureBagEndpoints(this IEndpointRouteBuilder app)
    {
        var bags = app.MapGroup("/api/departure/bags").RequireAuthorization();

        bags.MapGet("/{tagNumber}", GetBagByTag)
            .WithName("GetBagByTag")
            .Produces<DepartureBagDto>()
            .ProducesProblem(404);

        bags.MapGet("/", GetBagsForFlight)
            .WithName("GetBagsForFlight")
            .Produces<IReadOnlyList<DepartureBagDto>>();

        //bags.MapPost("/checkin", CheckInBag)
        //    .WithName("CheckInBag")
        //    .AddEndpointFilter<ValidationFilter<CheckInBagRequest>>()
        //    .Produces<BagDto>(201)
        //    .ProducesProblem(400)
        //    .RequireAuthorization(ScannerPolicies.BaggageAgent);

        //bags.MapPost("/{tagNumber}/offload", OffloadBag)
        //    .WithName("OffloadBag")
        //    .AddEndpointFilter<ValidationFilter<OffloadBagRequest>>()
        //    .Produces<BagDto>()
        //    .ProducesProblem(400)
        //    .ProducesProblem(404)
        //    .RequireAuthorization(ScannerPolicies.BaggageAgent);

        //bags.MapPost("/transfer", TransferBag)
        //    .WithName("TransferBag")
        //    .AddEndpointFilter<ValidationFilter<TransferBagRequest>>()
        //    .Produces<BagDto>()
        //    .ProducesProblem(400)
        //    .ProducesProblem(404)
        //    .RequireAuthorization(ScannerPolicies.BaggageAgent);

        //bags.MapGet("/{tagNumber}/journey", GetBagJourney)
        //    .WithName("GetBagJourney")
        //    .Produces<IReadOnlyList<ScanEventDto>>()
        //    .ProducesProblem(404);

        //bags.MapGet("/unmatched", GetUnmatchedBags)
        //    .WithName("GetUnmatchedBags")
        //    .Produces<IReadOnlyList<BagDto>>();

        return app;
    }

    private static async Task<Results<Ok<DepartureBagDto>, NotFound>> GetBagByTag(
        string tagNumber,
        IScannerDbContext db,
        HttpContext ctx,
        CancellationToken ct)
    {
        // Another company's tag number is reported as not found, like an unknown one.
        var bag = await db.DepartureBagSet
            .OwnedBy(ctx.GetCompanyScope())
            .Include(b => b.FlightPassenger).ThenInclude(p => p.Flight)
            .FirstOrDefaultAsync(b => b.TagNumber == tagNumber, ct);

        return bag is null ? TypedResults.NotFound() : TypedResults.Ok(bag.ToDto());
    }

    private static async Task<Ok<IReadOnlyList<DepartureBagDto>>> GetBagsForFlight(
        int flightId,
        IScannerDbContext db,
        HttpContext ctx,
        CancellationToken ct)
    {
        //var bags = await db.DepartureBagSet
        //    .Where(b => b.FlightId == flightId)
        //    .ToListAsync(ct);

        // A handling agent gets bags of its own flights only; another company's flight yields an empty list.
        var bags = await db.DepartureFlightPassengerSet
            .OwnedBy(ctx.GetCompanyScope())
            .Where(b => b.FlightId == flightId)
            .Join(db.DepartureBagSet, fp => fp.Id, b => b.FlightPassengerId, (fp, b) =>
            new DepartureBagDto(b.Id, b.FlightPassengerId, b.TagNumber, b.FlightPassenger.Flight.AirlineCode,
            b.FlightPassenger.Flight.FlightNumber, b.FlightPassenger.Flight.FlightIataDate, b.FlightPassenger.Destination,
            b.FlightPassenger.SecurityNumber, b.FlightPassenger.SequenceNumber, b.FlightPassenger.PassengerName,
            b.DepartureBaggageStatus.ToContract(), b.CheckedWeight, b.Class.ToContract(), b.IsDeleted))
            .ToListAsync(ct);

        return TypedResults.Ok<IReadOnlyList<DepartureBagDto>>(bags);
    }

    //private static async Task<Results<Created<BagDto>, BadRequest<string>>> CheckInBag(
    //    CheckInBagRequest request,
    //    IScannerDbContext db,
    //    CancellationToken ct)
    //{
    //    BagTagNumber.TryParse(request.TagNumber, out var tag);

    //    //if (!FlightKey.TryParse(request.FlightKey, out var flightKey))
    //    //    return TypedResults.BadRequest("Invalid flight key format.");

    //    var existing = await db.BagSet.FirstOrDefaultAsync(b => b.TagNumber == tag, ct);

    //    DepartureBag bag;
    //    if (existing is null)
    //    {
    //        bag = DepartureBag.Create(
    //            tag,
    //            Weight.FromKilograms(request.WeightKg),
    //            request.Class,
    //            request.PassengerId);
    //        db.BagSet.Add(bag);
    //    }
    //    else
    //    {
    //        bag = existing;
    //    }

    //    var result = bag.CheckIn(
    //        request.OperatorId,
    //        request.DeviceId,
    //        new Location(request.LocationCode),
    //        DateTime.UtcNow);

    //    if (result.IsFailure)
    //        return TypedResults.BadRequest(result.Error!);

    //    await db.SaveChangesAsync(ct);

    //    return TypedResults.Created($"/api/bags/{tag}", bag.ToDto());
    //}

    //private static async Task<Results<Ok<BagDto>, NotFound, BadRequest<string>>> OffloadBag(
    //    string tagNumber,
    //    OffloadBagRequest request,
    //    IScannerDbContext db,
    //    CancellationToken ct)
    //{
    //    if (!BagTagNumber.TryParse(tagNumber, out var tag))
    //        return TypedResults.NotFound();

    //    var bag = await db.BagSet.FirstOrDefaultAsync(b => b.TagNumber == tag, ct);
    //    if (bag is null) return TypedResults.NotFound();

    //    var result = bag.Offload(
    //        request.Reason,
    //        request.OperatorId,
    //        request.DeviceId,
    //        new Location(request.LocationCode),
    //        DateTime.UtcNow);

    //    if (result.IsFailure)
    //        return TypedResults.BadRequest(result.Error!);

    //    await db.SaveChangesAsync(ct);

    //    return TypedResults.Ok(bag.ToDto());
    //}

    //private static async Task<Results<Ok<BagDto>, NotFound, BadRequest<string>>> TransferBag(
    //    TransferBagRequest request,
    //    IScannerDbContext db,
    //    CancellationToken ct)
    //{
    //    //if (!BagTagNumber.TryParse(request.TagNumber, out var tag))
    //    //    return TypedResults.NotFound();

    //    //var bag = await db.BagSet.FirstOrDefaultAsync(b => b.TagNumber == tag, ct);
    //    //if (bag is null) return TypedResults.NotFound();

    //    //var result = bag.Transfer(targetFlight);
    //    //if (result.IsFailure)
    //    //    return TypedResults.BadRequest(result.Error!);

    //    //await db.SaveChangesAsync(ct);

    //    return TypedResults.NotFound();
    //}

    //private static async Task<Results<Ok<IReadOnlyList<ScanEventDto>>, NotFound>> GetBagJourney(
    //    string tagNumber,
    //    IScannerDbContext db,
    //    CancellationToken ct)
    //{
    //    if (!BagTagNumber.TryParse(tagNumber, out var tag))
    //        return TypedResults.NotFound();

    //    var bag = await db.BagSet
    //        .Include(n=>n.ScanHistory)
    //        .FirstOrDefaultAsync(b => b.TagNumber == tag, ct);

    //    if (bag is null) return TypedResults.NotFound();

    //    return TypedResults.Ok<IReadOnlyList<ScanEventDto>>(
    //        [.. bag.ScanHistory.Select(s => s.ToDto())]);
    //}

    //private static async Task<Ok<IReadOnlyList<BagDto>>> GetUnmatchedBags(
    //    string flightKey,
    //    IScannerDbContext db,
    //    CancellationToken ct)
    //{
    //    //if (!FlightKey.TryParse(flightKey, out var key))
    //    //    return TypedResults.Ok<IReadOnlyList<BagDto>>([]);

    //    //var bags = await db.BagSet
    //    //    .Where(b => b.FlightKey == key && b.PassengerId == null)
    //    //    .ToListAsync(ct);

    //    //return TypedResults.Ok<IReadOnlyList<BagDto>>([.. bags.Select(b => b.ToDto())]);

    //    return TypedResults.Ok<IReadOnlyList<BagDto>>([]);
    //}    
    private static DepartureBagDto ToDto(this DepartureBag departureBag) =>
    new(departureBag.Id, departureBag.FlightPassengerId,
        departureBag.TagNumber, departureBag.FlightPassenger.Flight.AirlineCode,
        departureBag.FlightPassenger.Flight.FlightNumber,
        departureBag.FlightPassenger.Flight.FlightIataDate,
        departureBag.FlightPassenger.Destination,
        departureBag.FlightPassenger.SecurityNumber, departureBag.FlightPassenger.SequenceNumber,
        departureBag.FlightPassenger.PassengerName,
        departureBag.DepartureBaggageStatus.ToContract(),
        departureBag.CheckedWeight,
        departureBag.Class.ToContract(),
        departureBag.IsDeleted
        );
}

