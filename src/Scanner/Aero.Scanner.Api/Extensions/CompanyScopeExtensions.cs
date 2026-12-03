using System.Linq.Expressions;
using Aero.Scanner.Contracts.Consts;
using Aero.Scanner.Domain.Aggregates.Bags;
using Aero.Scanner.Domain.Aggregates.Flights;
using Aero.Scanner.Domain.Security;

namespace Aero.Scanner.Api.Extensions;

/// <summary>
/// The one way endpoints reach company-owned data. Build the scope from the token with
/// <see cref="GetCompanyScope"/>, then start every query on a flight, passenger, bag or container
/// from the matching <c>OwnedBy(scope)</c>: rows of another handling company are simply not in the
/// result, so a lookup by id or tag number ends in the endpoint's normal not-found (404) branch and does
/// not reveal that the id exists. The rule itself lives in <see cref="CompanyScope"/>.
/// </summary>
public static class CompanyScopeExtensions
{
    /// <summary>Caller scope from the validated token claims. Nothing client supplied is used.</summary>
    public static CompanyScope GetCompanyScope(this HttpContext ctx) =>
        CompanyScope.From(
            ctx.User.FindFirst(ScannerClaimTypes.CompanyType)?.Value,
            ctx.User.FindFirst(ScannerClaimTypes.CompanyCode)?.Value);

    /// <summary>Departure flights the caller may reach.</summary>
    public static IQueryable<DepartureFlight> OwnedBy(this IQueryable<DepartureFlight> query, CompanyScope scope) =>
        query.WhereOwnedBy(scope, f => f.HandlingCompanyCode);

    /// <summary>Arrival flights the caller may reach.</summary>
    public static IQueryable<ArrivalFlight> OwnedBy(this IQueryable<ArrivalFlight> query, CompanyScope scope) =>
        query.WhereOwnedBy(scope, f => f.HandlingCompanyCode);

    public static IQueryable<DepartureFlightPassenger> OwnedBy(
        this IQueryable<DepartureFlightPassenger> query, CompanyScope scope) =>
        query.WhereOwnedBy(scope, p => p.Flight.HandlingCompanyCode);

    public static IQueryable<ArrivalFlightPassenger> OwnedBy(
        this IQueryable<ArrivalFlightPassenger> query, CompanyScope scope) =>
        query.WhereOwnedBy(scope, p => p.Flight.HandlingCompanyCode);

    public static IQueryable<DepartureBag> OwnedBy(this IQueryable<DepartureBag> query, CompanyScope scope) =>
        query.WhereOwnedBy(scope, b => b.FlightPassenger.Flight.HandlingCompanyCode);

    public static IQueryable<ArrivalBag> OwnedBy(this IQueryable<ArrivalBag> query, CompanyScope scope) =>
        query.WhereOwnedBy(scope, b => b.FlightPassenger.Flight.HandlingCompanyCode);

    /// <summary>Containers on departure flights the caller may reach (a container carries only a FlightId).</summary>
    public static IQueryable<Container> OwnedBy(
        this IQueryable<Container> query, CompanyScope scope, IQueryable<DepartureFlight> departureFlights)
    {
        if (scope.IsAirportOperator) return query;
        var reachableFlights = departureFlights.OwnedBy(scope);
        return query.Where(c => reachableFlights.Any(f => f.Id == c.FlightId));
    }

    /// <summary>
    /// Generic form for any entity with an owning company code: operator keeps the query, a handling
    /// agent gets rows whose code equals theirs, everyone else gets nothing.
    /// </summary>
    public static IQueryable<T> WhereOwnedBy<T>(
        this IQueryable<T> query, CompanyScope scope, Expression<Func<T, string?>> owningCompanyCode)
    {
        if (scope.IsAirportOperator) return query;
        if (!scope.IsHandlingAgent) return query.Where(_ => false);

        var code = scope.CompanyCode;
        var equals = Expression.Equal(owningCompanyCode.Body, Expression.Constant(code, typeof(string)));
        return query.Where(Expression.Lambda<Func<T, bool>>(equals, owningCompanyCode.Parameters));
    }
}
