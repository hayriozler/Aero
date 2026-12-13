using System.Security.Claims;
using Aero.Scanner.Api.Extensions;
using Aero.Scanner.Application.Mapping;
using Aero.Scanner.Application.Scans;
using Aero.Scanner.Application.Interfaces;
using Aero.Scanner.Application.Tracking;
using Aero.Scanner.Contracts.Consts;
using Aero.Scanner.Contracts.Dtos;
using Aero.Scanner.Contracts.Requests;
using Aero.Scanner.Domain.Aggregates.Bags;
using Aero.Scanner.Domain.Aggregates.Tracking;
using Aero.Shared.Contracts.Messaging;
using Aero.Shared.Messaging;
using Aero.Shared.WebUtilities.Validations;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using System.Globalization;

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

        // The same tag number can exist on several flights, so a tag query returns a list.
        bags.MapGet("/search", SearchBags)
            .WithName("SearchBagsByTag")
            .Produces<IReadOnlyList<BagSearchResultDto>>()
            .ProducesProblem(400);

        bags.MapPost("/{id:long}/unload", UnloadBag)
            .RequireAuthorization(ScannerPolicies.AnyRole)
            .WithName("UnloadBag")
            .Produces<BagSearchResultDto>()
            .ProducesProblem(404)
            .ProducesProblem(409);

        bags.MapPost("/{id:long}/load", LoadBag)
            .RequireAuthorization(ScannerPolicies.AnyRole)
            .WithName("LoadBag")
            .Produces<BagSearchResultDto>()
            .ProducesProblem(404)
            .ProducesProblem(409);

        bags.MapPost("/{id:long}/force-load", ForceLoadBag)
            .RequireAuthorization(ScannerPolicies.AnyRole)
            .AddEndpointFilter<EndPointValidationFilter<ForceLoadBagRequest>>()
            .WithName("ForceLoadBag")
            .Produces<BagSearchResultDto>()
            .ProducesProblem(400)
            .ProducesProblem(404)
            .ProducesProblem(409);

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

    // Maximum rows a tag search returns; a real tag matches a handful of flights at most.
    private const int _maxSearchRows = 100;
    // System configuration prefix of the force load reasons the airport operator maintains (the key is limited to 25 characters).
    internal const string ForceReasonPrefix = "FORCE_REASON.";

    private static async Task<Results<Ok<IReadOnlyList<BagSearchResultDto>>, BadRequest<string>>> SearchBags(
        string tagNumber,
        IScannerDbContext db,
        HttpContext ctx,
        int? flightId = null,
        CancellationToken ct = default)
    {
        var tag = tagNumber?.Trim();
        if (string.IsNullOrEmpty(tag))
            return TypedResults.BadRequest("Bag tag number is required.");

        // Bags of another handling company are not in the query at all (OwnedBy); an airport operator sees every bag.
        var query = db.DepartureBagSet
            .OwnedBy(ctx.GetCompanyScope())
            .Where(b => b.TagNumber == tag && !b.IsDeleted);
        if (flightId is > 0)
            query = query.Where(b => b.FlightPassenger.FlightId == flightId);

        var rows = await query
            .OrderByDescending(b => b.FlightPassenger.Flight.ScheduledDateTime)
            .Take(_maxSearchRows)
            .Select(b => new BagSearchResultDto(
                b.Id, b.TagNumber, b.FlightPassenger.PassengerName, b.FlightPassenger.FlightId,
                b.FlightPassenger.Flight.AirlineCode, b.FlightPassenger.Flight.FlightNumber,
                b.FlightPassenger.Flight.FlightIataDate, b.Destination,
                b.DepartureBaggageStatus.ToContract(), b.CheckedWeight, b.Class.ToContract()))
            .ToListAsync(ct);

        return TypedResults.Ok<IReadOnlyList<BagSearchResultDto>>(rows);
    }

    private static Task<Results<Ok<BagSearchResultDto>, NotFound, Conflict<string>>> UnloadBag(
        long id, UnloadBagRequest request, IScannerDbContext db, TrackingRecorder recorder, ScanReceipts receipts, HttpContext ctx,
        CancellationToken ct) =>
        OnceAsync(receipts, ctx, request.ScanId, request.DeviceId, MessageTypes.ScanUnload, DepartureBagKey(id), new { id, request.FlightId },
            () => ApplyUnload(id, request, db, recorder, ctx, ct),
            async Task<Results<Ok<BagSearchResultDto>, NotFound, Conflict<string>>> () => await CurrentAsync(db, ctx, id, ct) is { } bag ? TypedResults.Ok(bag) : TypedResults.NotFound(),
            () => TypedResults.Conflict(ScanIdUsedElsewhere), ct);

    private static async Task<Results<Ok<BagSearchResultDto>, NotFound, Conflict<string>>> ApplyUnload(
        long id, UnloadBagRequest request, IScannerDbContext db, TrackingRecorder recorder, HttpContext ctx, CancellationToken ct)
    {
        var bag = await FindOwnedBagAsync(db, ctx, id, ct);
        if (bag is null) return TypedResults.NotFound();
        if (WrongFlight(bag, request.FlightId) is { } wrong) return TypedResults.Conflict(wrong);
        if (!bag.CanUnload)
            return TypedResults.Conflict($"Bag {bag.TagNumber} is {bag.DepartureBaggageStatus} and cannot be unloaded.");

        bag.Unload(await FindHhtIdAsync(db, request.DeviceId, ct), UserName(ctx));
        await recorder.RecordAsync(Scan(bag, TrackingEventType.Offloaded), ct);
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(ToSearchResult(bag));
    }

    private static Task<Results<Ok<BagSearchResultDto>, NotFound, Conflict<string>>> LoadBag(
        long id, LoadBagRequest request, IScannerDbContext db, TrackingRecorder recorder, ScanReceipts receipts, HttpContext ctx,
        CancellationToken ct) =>
        OnceAsync(receipts, ctx, request.ScanId, request.DeviceId, MessageTypes.ScanLoad, DepartureBagKey(id), new { id, request.FlightId },
            () => ApplyLoad(id, request, db, recorder, ctx, ct),
            async Task<Results<Ok<BagSearchResultDto>, NotFound, Conflict<string>>> () => await CurrentAsync(db, ctx, id, ct) is { } bag ? TypedResults.Ok(bag) : TypedResults.NotFound(),
            () => TypedResults.Conflict(ScanIdUsedElsewhere), ct);

    private static async Task<Results<Ok<BagSearchResultDto>, NotFound, Conflict<string>>> ApplyLoad(
        long id, LoadBagRequest request, IScannerDbContext db, TrackingRecorder recorder, HttpContext ctx, CancellationToken ct)
    {
        var bag = await FindOwnedBagAsync(db, ctx, id, ct);
        if (bag is null) return TypedResults.NotFound();
        if (WrongFlight(bag, request.FlightId) is { } wrong) return TypedResults.Conflict(wrong);
        if (!bag.CanLoad)
            return TypedResults.Conflict($"Bag {bag.TagNumber} is {bag.DepartureBaggageStatus} and cannot be loaded.");

        bag.Load(await FindHhtIdAsync(db, request.DeviceId, ct), UserName(ctx));
        await recorder.RecordAsync(Scan(bag, TrackingEventType.LoadedOnAircraft), ct);
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(ToSearchResult(bag));
    }

    private static Task<Results<Ok<BagSearchResultDto>, NotFound, BadRequest<string>, Conflict<string>>> ForceLoadBag(
        long id, ForceLoadBagRequest request, IScannerDbContext db, TrackingRecorder recorder, ScanReceipts receipts, HttpContext ctx,
        CancellationToken ct) =>
        OnceAsync(receipts, ctx, request.ScanId, request.DeviceId, MessageTypes.ScanForceLoad, DepartureBagKey(id),
            new { id, request.FlightId, request.ReasonCode },
            () => ApplyForceLoad(id, request, db, recorder, ctx, ct),
            async Task<Results<Ok<BagSearchResultDto>, NotFound, BadRequest<string>, Conflict<string>>> () => await CurrentAsync(db, ctx, id, ct) is { } bag ? TypedResults.Ok(bag) : TypedResults.NotFound(),
            () => TypedResults.Conflict(ScanIdUsedElsewhere), ct);

    private static async Task<Results<Ok<BagSearchResultDto>, NotFound, BadRequest<string>, Conflict<string>>> ApplyForceLoad(
        long id, ForceLoadBagRequest request, IScannerDbContext db, TrackingRecorder recorder, HttpContext ctx, CancellationToken ct)
    {
        var bag = await FindOwnedBagAsync(db, ctx, id, ct);
        if (bag is null) return TypedResults.NotFound();

        // Only a reason the operator has defined is accepted, so the history never carries free text.
        if (request.FlightId <= 0)
            return TypedResults.BadRequest("Flight id is required for a force load.");
        if (WrongFlight(bag, request.FlightId) is { } wrong) return TypedResults.Conflict(wrong);

        var reasonCode = request.ReasonCode.Trim().ToUpperInvariant();
        if (!await db.SystemConfigurationSet.AnyAsync(s => s.Key == ForceReasonPrefix + reasonCode, ct))
            return TypedResults.BadRequest($"Unknown force load reason '{reasonCode}'.");
        if (!bag.CanForceLoad)
            return TypedResults.Conflict($"Bag {bag.TagNumber} is {bag.DepartureBaggageStatus} and cannot be force loaded.");

        bag.ForceLoad(await FindHhtIdAsync(db, request.DeviceId, ct), UserName(ctx));
        await recorder.RecordAsync(Scan(bag, TrackingEventType.LoadedOnAircraft) with
        {
            ResultCode = BagTrackingEvent.ForcedResult,
            ReasonCode = reasonCode
        }, ct);
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(ToSearchResult(bag));
    }

    private static async Task<BagSearchResultDto?> CurrentAsync(IScannerDbContext db, HttpContext ctx, long id, CancellationToken ct) =>
        await FindOwnedBagAsync(db, ctx, id, ct) is { } bag ? ToSearchResult(bag) : null;

    private static string DepartureBagKey(long id) => string.Create(CultureInfo.InvariantCulture, $"departure:{id}");

    internal const string ScanIdUsedElsewhere = "This scan id was already used for another bag or operation.";

    /// <summary>
    /// Applies an action once per scan id. Without one (a handheld that does not send it) the action is applied as it is. A repeat
    /// is answered by <paramref name="repeated"/> without looking at the flight or the bag's status, which the first one changed.
    /// </summary>
    internal static Task<TResult> OnceAsync<TResult>(
        ScanReceipts receipts, HttpContext ctx, Guid? scanId, string? deviceId, string type, string bag, object data,
        Func<Task<TResult>> apply, Func<Task<TResult>> repeated, Func<TResult> usedElsewhere, CancellationToken ct)
        where TResult : INestedHttpResult =>
        scanId is not { } id || id == Guid.Empty
            ? apply()
            : receipts.OnceAsync(new ScanReceipt(ScanSource(ctx, deviceId), id, type, bag, data), apply,
                // A refusal keeps no receipt, so the same id can be tried again.
                result => result.Result is IStatusCodeHttpResult { StatusCode: StatusCodes.Status200OK },
                repeated, usedElsewhere, ct);

    // The device of the token; a caller signed in as a person has none, so the device it names, or else its user name.
    private static string ScanSource(HttpContext ctx, string? deviceId)
    {
        var device = ctx.User.FindFirst("device_id")?.Value;
        if (string.IsNullOrWhiteSpace(device)) device = deviceId;
        var source = string.IsNullOrWhiteSpace(device)
            ? $"user:{UserName(ctx)}"
            : $"device:{device.Trim().ToUpperInvariant()}";
        return source.Length <= InboxMessage.MaxSourceLength ? source : source[..InboxMessage.MaxSourceLength];
    }

    // The bag holds the handheld and user of the operation that was just applied to it.
    private static TrackingFact Scan(DepartureBag bag, TrackingEventType eventType) =>
        TrackingFact.Of(bag, bag.FlightPassenger.Flight, TrackingSource.Scan, eventType) with
        {
            HandheldTerminalId = bag.HhtId,
            UserName = bag.UserName
        };

    /// <summary>The conflict text when the bag does not belong to the flight the operator works on; null when it does or no flight was sent.</summary>
    internal static string? WrongFlight(DepartureBag bag, int? flightId) =>
        flightId is > 0 && bag.FlightPassenger.FlightId != flightId
            ? $"Bag {bag.TagNumber} does not belong to this flight."
            : null;

    private static Task<DepartureBag?> FindOwnedBagAsync(IScannerDbContext db, HttpContext ctx, long id, CancellationToken ct) =>
        db.DepartureBagSet
            .OwnedBy(ctx.GetCompanyScope())
            .Include(b => b.FlightPassenger).ThenInclude(p => p.Flight)
            .FirstOrDefaultAsync(b => b.Id == id, ct);

    internal static async Task<int?> FindHhtIdAsync(IScannerDbContext db, string? deviceId, CancellationToken ct)
    {
        var device = deviceId?.Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(device)) return null;
        return await db.HandheldTerminalSet.Where(h => h.DeviceId == device).Select(h => (int?)h.Id).FirstOrDefaultAsync(ct);
    }

    // The tracking events keep the user name in 20 characters.
    internal static string? UserName(HttpContext ctx)
    {
        // The JWT bearer renames the token's "unique_name" claim to ClaimTypes.Name (MapInboundClaims).
        var name = ctx.User.FindFirst(ClaimTypes.Name)?.Value ?? ctx.User.FindFirst("unique_name")?.Value;
        return name is { Length: > 20 } ? name[..20] : name;
    }

    private static BagSearchResultDto ToSearchResult(DepartureBag b) => new(
        b.Id, b.TagNumber, b.FlightPassenger.PassengerName, b.FlightPassenger.FlightId,
        b.FlightPassenger.Flight.AirlineCode, b.FlightPassenger.Flight.FlightNumber,
        b.FlightPassenger.Flight.FlightIataDate, b.Destination,
        b.DepartureBaggageStatus.ToContract(), b.CheckedWeight, b.Class.ToContract());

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

