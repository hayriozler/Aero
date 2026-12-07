using Aero.Scanner.Api.Extensions;
using Aero.Scanner.Application.Mapping;
using Aero.Scanner.Application.Interfaces;
using Aero.Scanner.Contracts.Consts;
using Aero.Scanner.Contracts.Dtos;
using Aero.Scanner.Domain.Enums;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Aero.Scanner.Api.Endpoints;

public static class DashboardEndpoints
{
    private static readonly DepartureFlightStatus[] _activeStatuses =
    [
        DepartureFlightStatus.CheckInOpen,
        DepartureFlightStatus.Boarding,
        DepartureFlightStatus.FinalCall
    ];

    public static IEndpointRouteBuilder MapDashboardEndpoints(this IEndpointRouteBuilder app)
    {
        // Every role sees the dashboard; the handler scopes the counts and flights to the caller's company.
        var dashboard = app.MapGroup("/api/dashboard")
            .RequireAuthorization(ScannerPolicies.AnyRole);

        dashboard.MapGet("/summary", GetSummary)
            .WithName("GetDashboardSummary")
            .Produces<DashboardSummaryDto>()
            ;

        return app;
    }

    private static async Task<Ok<DashboardSummaryDto>> GetSummary(
        IScannerDbContext db,
        HttpContext ctx,
        CancellationToken ct)
    {
        var today = DateTime.UtcNow.Date;

        // Handling agents (ramp supervisors) see counts and flights of their own company only.
        var scope = ctx.GetCompanyScope();

        var activeFlights = await db.DepartureFlightSet
            .OwnedBy(scope)
            .CountAsync(f => _activeStatuses.Contains(f.FlightStatus), ct);
        var bagsScannedToday = 0;
        //var bagsScannedToday = await db.DepartureBagSet
        //    .Join(db.FlightPassengerSet,
        //        bag => bag.FlightPassengerId,
        //        flight => flight.Id,
        //        (bag, flight) => new { bag, flight })
        //    .CountAsync(b => b.bag.UpdatedAt >= today
        //        && _activeStatuses.Contains(b..FlightStatus), ct);

        var reconErrors = await db.DepartureBagSet
            .OwnedBy(scope)
            .CountAsync(b => b.DepartureBaggageStatus == DepartureBaggageStatus.Unknown, ct);

        var flights = await db.DepartureFlightSet
            .OwnedBy(scope)
            .Where(f => _activeStatuses.Contains(f.FlightStatus))
            .OrderBy(f => f.ScheduledDateTime)
            .Take(10)
            .Select(f => new
            {
                f.AirlineCode,
                f.FlightNumber,
                f.NextAirport,
                f.DestinationAirport,
                f.ScheduledDateTime,
                f.EstimatedDateTime,
                f.FlightStatus,
                f.Gate,
                f.CheckIn,
                f.Terminal,
                Recon = f.ReconciliationRecords
                    .OrderByDescending(r => r.SnapshotAt)
                    .Select(r => new
                    {
                        r.ExpectedBagCount,
                        r.LoadedBagCount,
                        r.MissingBagCount,
                        r.OffloadedCount,
                        r.RushBagCount
                    })
                    .FirstOrDefault()
            })
            .ToListAsync(ct);

        var flightRows = flights.Select(f =>
        {
            var expected = f.Recon?.ExpectedBagCount ?? 0;
            var loaded = f.Recon?.LoadedBagCount ?? 0;
            var missing = f.Recon?.MissingBagCount ?? 0;
            var offloaded = f.Recon?.OffloadedCount ?? 0;
            var rush = f.Recon?.RushBagCount ?? 0;
            var pct = expected > 0 ? (int)Math.Round(loaded * 100.0 / expected) : 0;

            return new FlightReconciliationRowDto(
                FlightNo: f.AirlineCode + f.FlightNumber,
                ScheduledDeparture: f.ScheduledDateTime.ToString("HH:mm"),
                EstimatedDeparture: f.EstimatedDateTime?.ToString("HH:mm"),
                Gate: f.Gate,
                CheckIn: f.CheckIn,
                Terminal: f.Terminal,
                FlightStatus: f.FlightStatus.ToContract(),
                ExpectedBagCount: expected,
                LoadedBagCount: loaded,
                MissingBagCount: missing,
                OffloadedCount: offloaded,
                RushBagCount: rush,
                ReconciliationPercent: pct,
                HasMismatch: missing > 0,
                NextAirport: f.NextAirport,
                DestinationAirport: f.DestinationAirport);
        }).ToList();

        var throughput = await db.DepartureBagSet
            .OwnedBy(scope)
            .CountAsync(b => b.UpdatedAt >= DateTime.UtcNow.AddMinutes(-1), ct);

        return TypedResults.Ok(new DashboardSummaryDto(
            ActiveFlights: activeFlights,
            TotalBagsScannedToday: bagsScannedToday,
            ReconciliationErrors: reconErrors,
            ThroughputPerMinute: throughput,
            FlightReconciliations: flightRows));
    }
}
