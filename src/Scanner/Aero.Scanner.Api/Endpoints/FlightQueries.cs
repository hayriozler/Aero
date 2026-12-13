using Aero.Scanner.Contracts.Consts;
using Aero.Scanner.Domain.Interfaces;

namespace Aero.Scanner.Api.Endpoints;

/// <summary>What the arrival and the departure flight routes share.</summary>
internal static class FlightQueries
{
    /// <summary>Maps <c>/api/{direction}/flights</c> and <c>/api/{direction}/flights/{id}</c>.</summary>
    public static IEndpointRouteBuilder MapFlightQueries<TDto>(
        this IEndpointRouteBuilder app, string direction, Delegate list, Delegate get)
    {
        var flights = app.MapGroup($"/api/{direction.ToLowerInvariant()}/flights")
            .RequireAuthorization(ScannerPolicies.AnyRole);

        flights.MapGet("", list)
            .WithName($"List{direction}Flights")
            .Produces<IReadOnlyList<TDto>>();

        flights.MapGet("/{id:int}", get)
            .WithName($"Get{direction}Flight")
            .Produces<TDto>()
            .ProducesProblem(404);

        return app;
    }

    /// <summary>
    /// The filters of a flight list. Without <paramref name="from"/> and <paramref name="to"/> the window is three days
    /// back to three days ahead.
    /// </summary>
    public static IQueryable<TFlight> Listed<TFlight>(
        this IQueryable<TFlight> query, DateOnly? from, DateOnly? to, string? airlineCode, string? flightIataDate)
        where TFlight : class, IFlight
    {
        var fromUtc = (from ?? DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-3))).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var toUtc = (to ?? DateOnly.FromDateTime(DateTime.UtcNow.AddDays(3))).ToDateTime(TimeOnly.MaxValue, DateTimeKind.Utc);

        query = query.Where(f => f.ScheduledDateTime >= fromUtc && f.ScheduledDateTime <= toUtc);
        if (!string.IsNullOrWhiteSpace(airlineCode)) query = query.Where(f => f.AirlineCode == airlineCode.ToUpperInvariant());
        if (!string.IsNullOrEmpty(flightIataDate)) query = query.Where(f => f.FlightIataDate == flightIataDate);
        return query;
    }
}
