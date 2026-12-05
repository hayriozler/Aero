using Aero.Flight.Application.Interfaces;
using Aero.Flight.Application.OpsFlights;
using Aero.Flight.Application.OpsFlights.Commands;
using Aero.Flight.Domain.Ops;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Contracts.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Quartz;

namespace Aero.Flight.Application.Scheduling;

[DisallowConcurrentExecution]
internal sealed class SeasonalFlightScheduleProcessorJob(
    IServiceScopeFactory scopeFactory, ITenantStore tenantStore, TimeProvider clock, ILogger<SeasonalFlightScheduleProcessorJob> logger)
    : IJob
{
    public ValueTask Execute(IJobExecutionContext context, CancellationToken cancellationToken)
    {
        var tenantId = context.MergedJobDataMap.GetString("tenantId")!;
        return TenantQuartzRunner.RunForTenantAsync(
            scopeFactory, tenantStore, logger, "Seasonal flight schedule processor", tenantId, ProcessForTenantAsync, cancellationToken);
    }

    private async Task ProcessForTenantAsync(IServiceProvider sp, TenantInfo tenant, CancellationToken ct)
    {
        var db = sp.GetRequiredService<IFlightDbContext>();
        var creationService = sp.GetRequiredService<IFlightCreationService>();

        var targetDate = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime.Date.AddDays(1));
        var targetDayOfWeek = ((int)new DateTime(targetDate.Year, targetDate.Month, targetDate.Day).DayOfWeek + 6) % 7 + 1;
        var targetStart = new DateTimeOffset(targetDate.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var targetEnd = targetStart.AddDays(1);

        var arrivalsCreated = await CreateArrivalsAsync(db, creationService, targetDate, targetDayOfWeek, targetStart, targetEnd, ct);
        var departuresCreated = await CreateDeparturesAsync(db, creationService, targetDate, targetDayOfWeek, targetStart, targetEnd, ct);

        logger.LogInformation(
            "Seasonal flight schedule processor created {ArrivalCount} arrival(s) and {DepartureCount} departure(s) for tenant {TenantId} on {Date}.",
            arrivalsCreated, departuresCreated, tenant.Id, targetDate);
    }

    private static async Task<int> CreateArrivalsAsync(
        IFlightDbContext db, IFlightCreationService creationService, DateOnly targetDate, int targetDayOfWeek,
        DateTimeOffset targetStart, DateTimeOffset targetEnd, CancellationToken ct)
    {
        var candidates = await db.SeasonalFlightScheduleArrivalFlightSet
            .AsNoTracking()
            .Include(f => f.Routings)
            .Include(f => f.Season)
            .Where(f => f.PeriodBegin < targetEnd && f.PeriodEnd >= targetStart
                && f.Season!.BeginDate < targetEnd && f.Season.EndDate >= targetStart)
            .ToListAsync(ct);
        var existing = await ExistingAsync(db.Query<ArrivalFlight>(), targetDate, ct);

        var created = 0;
        foreach (var candidate in candidates)
        {
            if (!OperatesOn(candidate.OpsDays, targetDayOfWeek)
                || existing.Contains((candidate.AirlineCode, FlightNumberFormat.Normalize(candidate.FlightNumber))))
                continue;

            var time = OnTargetDate(candidate.Sta, targetDate);
            var input = new ArrivalFlightCreationInput(
                candidate.AirlineCode, candidate.FlightNumber, time, candidate.OriginAirportCode,
                ExtraRoutings: [.. candidate.Routings.Where(r => r.LegNumber > 0).OrderBy(r => r.LegNumber).Select(r => (r.AirportCode, r.LegNumber))],
                CallSign: candidate.CallSign,
                AircraftTypeCode: candidate.AircraftTypeCode,
                Comment: candidate.Comment);

            var (outcome, _) = await creationService.CreateArrivalAsync(input, ct);
            if (outcome == CreateFlightOutcome.Created) created++;
        }

        return created;
    }

    private static async Task<int> CreateDeparturesAsync(
        IFlightDbContext db, IFlightCreationService creationService, DateOnly targetDate, int targetDayOfWeek,
        DateTimeOffset targetStart, DateTimeOffset targetEnd, CancellationToken ct)
    {
        var candidates = await db.SeasonalFlightScheduleDepartureFlightSet
            .AsNoTracking()
            .Include(f => f.Routings)
            .Include(f => f.Season)
            .Where(f => f.PeriodBegin < targetEnd && f.PeriodEnd >= targetStart
                && f.Season!.BeginDate < targetEnd && f.Season.EndDate >= targetStart)
            .ToListAsync(ct);
        var existing = await ExistingAsync(db.Query<DepartureFlight>(), targetDate, ct);

        var created = 0;
        foreach (var candidate in candidates)
        {
            if (!OperatesOn(candidate.OpsDays, targetDayOfWeek)
                || existing.Contains((candidate.AirlineCode, FlightNumberFormat.Normalize(candidate.FlightNumber))))
                continue;

            var time = OnTargetDate(candidate.Std, targetDate);
            var input = new DepartureFlightCreationInput(
                candidate.AirlineCode, candidate.FlightNumber, time, candidate.DestinationAirportCode,
                ExtraRoutings: [.. candidate.Routings.Where(r => r.LegNumber > 0).OrderBy(r => r.LegNumber).Select(r => (r.AirportCode, r.LegNumber))],
                CallSign: candidate.CallSign,
                AircraftTypeCode: candidate.AircraftTypeCode,
                Comment: candidate.Comment);

            var (outcome, _) = await creationService.CreateDepartureAsync(input, ct);
            if (outcome == CreateFlightOutcome.Created) created++;
        }

        return created;
    }
    // Flights already created for the day (an earlier run, or by hand), read once instead of checked one by one.
    private static async Task<HashSet<(string AirlineCode, string FlightNumber)>> ExistingAsync<TFlight>(
        IQueryable<TFlight> flights, DateOnly targetDate, CancellationToken ct) where TFlight : OpsFlight =>
        [.. await flights.Where(f => f.FlightDate == targetDate).Select(f => new ValueTuple<string, string>(f.AirlineCode, f.FlightNumber)).ToListAsync(ct)];

    private static DateTimeOffset OnTargetDate(DateTimeOffset scheduled, DateOnly targetDate) =>
        new(targetDate.Year, targetDate.Month, targetDate.Day, scheduled.Hour, scheduled.Minute, scheduled.Second, scheduled.Offset);

    private static bool OperatesOn(string? opsDays, int isoDayOfWeek) =>
        opsDays is { Length: 7 } && opsDays[isoDayOfWeek - 1] == (char)('0' + isoDayOfWeek);
}
