using Aero.Flight.Application.Interfaces;
using Aero.Flight.Application.OpsFlights;
using Aero.Flight.Domain.Ops;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Contracts.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Quartz;

namespace Aero.Flight.Application.Scheduling;


[DisallowConcurrentExecution]
internal sealed class FlightCreatorJob(
    IServiceScopeFactory scopeFactory, ITenantStore tenantStore, TimeProvider clock, ILogger<FlightCreatorJob> logger)
    : IJob
{
    public ValueTask Execute(IJobExecutionContext context, CancellationToken cancellationToken = default)
    {
        var tenantId = context.MergedJobDataMap.GetString("tenantId")!;
        return TenantQuartzRunner.RunForTenantAsync(
            scopeFactory, tenantStore, logger, "Flight creator", tenantId, CreateForTenantAsync, cancellationToken);
    }


    private async Task CreateForTenantAsync(IServiceProvider sp, TenantInfo tenant, CancellationToken ct)
    {
        var db = sp.GetRequiredService<IFlightDbContext>();

        var airlines = await db.AirlineSet.ToListAsync(ct);
        var airports = await db.AirportSet.ToListAsync(ct);
        if (airlines.Count == 0 || airports.Count == 0)
        {
            logger.LogInformation("Flight creator skipped tenant {TenantId}: no airline/airport Metadata data.", tenant.Id);
            return;
        }

        var random = Random.Shared;
        var airline = airlines[random.Next(airlines.Count)];
        var airport = airports[random.Next(airports.Count)];
        var flightNumber = FlightNumberFormat.Normalize($"{airline.IataCode}{random.Next(100, 9999)}");
        var scheduled = clock.GetUtcNow().AddHours(random.Next(6, 18));

        var day = await FlightDay.LoadAsync(db, ct);
        var arrives = random.Next(2) == 0;
        var flightDate = day.Of(scheduled);
        if (arrives
            ? await FlightDay.IsTakenAsync<ArrivalFlight>(db, flightNumber, flightDate, 0, ct)
            : await FlightDay.IsTakenAsync<DepartureFlight>(db, flightNumber, flightDate, 0, ct))
            return;

        var countryType = await sp.GetRequiredService<IFlightCountryTypeResolver>().ResolveAsync([airport.Id], ct);
        OpsFlight flight = arrives
            ? ArrivalFlight.Create(airline.Id, flightNumber, scheduled, airport.Id, countryType, airport.Id)
            : DepartureFlight.Create(airline.Id, flightNumber, scheduled, airport.Id, countryType, airport.Id);

        flight.SetFlightDate(flightDate);

        db.Add(flight);
        await db.SaveChangesAsync(ct);

        logger.LogInformation("Flight creator created {FlightNumber} ({Direction}) for tenant {TenantId}.",
            flightNumber, flight is ArrivalFlight ? "Arrival" : "Departure", tenant.Id);
    }

}
