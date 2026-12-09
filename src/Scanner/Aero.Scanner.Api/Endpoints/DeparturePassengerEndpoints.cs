using Aero.Scanner.Api.Extensions;
using Aero.Scanner.Application.Interfaces;
using Aero.Scanner.Contracts.Dtos;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Aero.Scanner.Api.Endpoints;

public static class DeparturePassengerEndpoints
{
    private const int _minNameLength = 3;
    private const int _maxRows = 100;

    public static IEndpointRouteBuilder MapDeparturePassengerEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGroup("/api/departure/passengers")
            .RequireAuthorization()
            .MapGet("/search", SearchPassengers)
            .WithName("SearchDeparturePassengers")
            .Produces<IReadOnlyList<PassengerSearchResultDto>>()
            .ProducesProblem(400);

        return app;
    }

    private static async Task<Results<Ok<IReadOnlyList<PassengerSearchResultDto>>, BadRequest<string>>> SearchPassengers(
        string name,
        IScannerDbContext db,
        HttpContext ctx,
        int? flightId = null,
        CancellationToken ct = default)
    {
        var text = name?.Trim();
        if (string.IsNullOrEmpty(text) || text.Length < _minNameLength)
            return TypedResults.BadRequest($"Enter at least {_minNameLength} characters of the passenger name.");

        // The user's text is matched literally, never as a LIKE pattern.
        var pattern = "%" + text.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_") + "%";

        // Passengers of another handling company are not in the query at all (OwnedBy); an airport operator sees every passenger.
        var query = db.DepartureFlightPassengerSet
            .OwnedBy(ctx.GetCompanyScope())
            .Where(p => EF.Functions.ILike(p.PassengerName, pattern));
        if (flightId is > 0)
            query = query.Where(p => p.FlightId == flightId);

        var rows = await query
            .OrderByDescending(p => p.Flight.ScheduledDateTime)
            .ThenBy(p => p.PassengerName)
            .Take(_maxRows)
            .Select(p => new
            {
                p.Id,
                p.PassengerName,
                p.SequenceNumber,
                p.Seat,
                p.FlightId,
                p.Flight.AirlineCode,
                p.Flight.FlightNumber,
                p.Flight.FlightIataDate,
                p.Destination,
                p.PassengerStatus,
                BagCount = db.DepartureBagSet.Count(b => b.FlightPassengerId == p.Id && !b.IsDeleted)
            })
            .ToListAsync(ct);

        return TypedResults.Ok<IReadOnlyList<PassengerSearchResultDto>>(
            [.. rows.Select(r => new PassengerSearchResultDto(
                r.Id, r.PassengerName, r.SequenceNumber, r.Seat, r.FlightId, r.AirlineCode, r.FlightNumber,
                r.FlightIataDate, r.Destination, r.PassengerStatus.ToString(), r.BagCount))]);
    }
}
