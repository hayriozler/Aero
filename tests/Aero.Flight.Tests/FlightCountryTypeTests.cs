using Aero.Flight.Application.OpsFlights;
using Aero.Flight.Application.OpsFlights.Commands;
using Aero.Flight.Application.OpsFlights.Resources;
using Aero.Flight.Application.Rules;
using Aero.Flight.Contracts.Requests.Flights;
using Aero.Flight.Domain.Metadatas;
using Aero.Flight.Domain.Ops;
using Aero.Flight.Domain.Rules;
using Aero.Flight.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aero.Flight.Tests;

public class FlightCountryTypeTests
{
    private static readonly DateTimeOffset _noon = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class NoRules : IRuleEngine
    {
        public Task EvaluateAsync(RuleTrigger trigger, OpsFlight flight, CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class NoAutoClose : IResourceAutoCloseService
    {
        public Task CloseAllIfCompletedAsync(ArrivalFlight flight, CancellationToken ct) => Task.CompletedTask;
        public Task CloseAllIfCompletedAsync(DepartureFlight flight, CancellationToken ct) => Task.CompletedTask;
    }

    // AYT is domestic (D, lower severity), LHR and JFK international (I).
    private static async Task<AeroFlightDbContext> ContextAsync(string name)
    {
        var context = new AeroFlightDbContext(new DbContextOptionsBuilder<AeroFlightDbContext>().UseInMemoryDatabase(name).Options);
        foreach (var (code, severity) in new[] { ("D", 1), ("I", 2) })
        {
            var type = (CountryType)Activator.CreateInstance(typeof(CountryType), nonPublic: true)!;
            context.Entry(type).Property(t => t.Code).CurrentValue = code;
            context.Entry(type).Property(t => t.Severity).CurrentValue = severity;
            context.Add(type);
        }

        context.AddRange(Country.Create("TR", "Turkey", "D"), Country.Create("GB", "United Kingdom", "I"), Country.Create("US", "United States", "I"));
        foreach (var (airport, country) in new[] { ("AYT", "TR"), ("LHR", "GB"), ("JFK", "US") })
        {
            var entity = Airport.Create(airport);
            entity.Update(airport, null, airport, null, country, null);
            context.Add(entity);
        }

        await context.SaveChangesAsync(Ct);
        return context;
    }

    private static FlightCreationService Creation(AeroFlightDbContext context) => new(
        context, new NoRules(), new FlightCountryTypeResolver(context), new FlightAutoLinker(context), null!);

    private static FlightUpdateService Update(AeroFlightDbContext context) => new(
        context, new NoRules(), new FlightCountryTypeResolver(context), new FlightAutoLinker(context), new NoAutoClose());

    [Fact]
    public async Task An_arrival_takes_its_country_type_from_origin_and_previous_on_create_and_edit()
    {
        await using var context = await ContextAsync(nameof(An_arrival_takes_its_country_type_from_origin_and_previous_on_create_and_edit));
        var (_, flight) = await Creation(context).CreateArrivalAsync(new ArrivalFlightCreationInput("TK", "100", _noon, "LHR"), Ct);
        Assert.Equal("I", flight!.CountryType);

        // The edit screen sends the origin as the previous airport of a direct flight.
        await Update(context).ReplaceArrivalAsync(flight.Id, new UpdateArrivalFlightRequest(_noon, "AYT", "J", "100", "SKD", PreviousAirportCode: "AYT"), Ct);
        Assert.Equal("D", flight.CountryType);

        await Update(context).ReplaceArrivalAsync(flight.Id, new UpdateArrivalFlightRequest(_noon, "AYT", "J", "100", "SKD", PreviousAirportCode: "JFK"), Ct);
        Assert.Equal("I", flight.CountryType);
    }

    [Fact]
    public async Task A_departure_takes_its_country_type_from_final_destination_and_next_on_create_and_edit()
    {
        await using var context = await ContextAsync(nameof(A_departure_takes_its_country_type_from_final_destination_and_next_on_create_and_edit));
        var (_, flight) = await Creation(context).CreateDepartureAsync(new DepartureFlightCreationInput("TK", "101", _noon, "AYT"), Ct);
        Assert.Equal("D", flight!.CountryType);

        await Update(context).ReplaceDepartureAsync(flight.Id, new UpdateDepartureFlightRequest(_noon, "LHR", "J", "101", "SKD"), Ct);
        Assert.Equal("I", flight.CountryType);

        await Update(context).ReplaceDepartureAsync(flight.Id, new UpdateDepartureFlightRequest(_noon, "AYT", "J", "101", "SKD", NextAirportCode: "AYT"), Ct);
        Assert.Equal("D", flight.CountryType);
    }
}
