using Aero.Flight.Application.OpsFlights;
using Aero.Flight.Application.OpsFlights.Commands;
using Aero.Flight.Application.OpsFlights.Resources;
using Aero.Flight.Application.Rules;
using Aero.Flight.Domain.Metadatas;
using Aero.Flight.Domain.Ops;
using Aero.Flight.Domain.Rules;
using Aero.Flight.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aero.Flight.Tests;

// The flight create and update services over an in-memory database with three airports.
internal static class FlightServices
{
    private sealed class NoRules : IRuleEngine
    {
        public Task EvaluateAsync(RuleTrigger trigger, OpsFlight flight, CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class NoAutoClose : IResourceAutoCloseService
    {
        public Task CloseAllIfCompletedAsync(ArrivalFlight flight, CancellationToken ct) => Task.CompletedTask;
        public Task CloseAllIfCompletedAsync(DepartureFlight flight, CancellationToken ct) => Task.CompletedTask;
    }

    public static IRuleEngine Rules { get; } = new NoRules();
    public static IResourceAutoCloseService AutoClose { get; } = new NoAutoClose();

    // ZMA is domestic (D, lower severity), LHR and JFK international (I).
    public static async Task<AeroFlightDbContext> ContextAsync(string name)
    {
        var context = new AeroFlightDbContext(new DbContextOptionsBuilder<AeroFlightDbContext>().UseInMemoryDatabase(name).Options);
        await SeedAsync(context);
        return context;
    }

    public static async Task SeedAsync(AeroFlightDbContext context)
    {
        foreach (var (code, severity) in new[] { ("D", 1), ("I", 2) })
        {
            var type = (CountryType)Activator.CreateInstance(typeof(CountryType), nonPublic: true)!;
            context.Entry(type).Property(t => t.Code).CurrentValue = code;
            context.Entry(type).Property(t => t.Severity).CurrentValue = severity;
            context.Add(type);
        }

        context.AddRange(Country.Create("ZZ", "Zetaland", "D"), Country.Create("GB", "United Kingdom", "I"), Country.Create("US", "United States", "I"));
        foreach (var (airport, country) in new[] { ("ZMA", "ZZ"), ("LHR", "GB"), ("JFK", "US") })
        {
            var entity = Airport.Create(airport);
            entity.Update(airport, null, airport, null, country, null);
            context.Add(entity);
        }

        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    public static FlightCreationService Creation(AeroFlightDbContext context) => new(
        context, new NoRules(), new FlightCountryTypeResolver(context), new FlightAutoLinker(context), null!);

    public static FlightUpdateService Update(AeroFlightDbContext context) => new(
        context, new NoRules(), new FlightCountryTypeResolver(context), new FlightAutoLinker(context), new NoAutoClose());
}
