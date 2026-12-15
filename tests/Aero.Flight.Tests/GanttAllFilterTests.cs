using System.Text.Json;
using Aero.Flight.Application.OpsFlights.Queries;
using Aero.Flight.Application.Resources;
using Aero.Flight.Domain.Ops;
using Aero.Flight.Infrastructure.Persistence;
using Aero.Flight.Web.Shared;
using Microsoft.EntityFrameworkCore;

namespace Aero.Flight.Tests;

// The reference data has a country type "A" labelled "All"; picking it must not filter.
public class GanttAllFilterTests
{
    private static readonly DateTimeOffset _noon = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // Unassigned: 100 T1/I, 101 T1/D, 102 T2/I, 103 none (as the flight creator job makes them). Assigned the same way: 200-203.
    private static async Task<AeroFlightDbContext> ContextAsync(string name)
    {
        var context = new AeroFlightDbContext(new DbContextOptionsBuilder<AeroFlightDbContext>().UseInMemoryDatabase(name).Options);
        var flights = new (string Number, string? Terminal, string? CountryType)[]
        {
            ("100", "T1", "I"), ("101", "T1", "D"), ("102", "T2", "I"), ("103", null, null),
            ("200", "T1", "I"), ("201", "T1", "D"), ("202", "T2", "I"), ("203", null, null),
        }.Select(f =>
        {
            var flight = ArrivalFlight.Create("TK", f.Number, _noon, "LHR");
            if (f.Terminal is not null) flight.UpdateTerminal(f.Terminal);
            if (f.CountryType is not null) flight.UpdateCountryType(f.CountryType);
            return flight;
        }).ToList();
        context.AddRange(flights);
        await context.SaveChangesAsync(Ct);
        foreach (var flight in flights.Where(f => f.FlightNumber.StartsWith('2')))
            flight.AddGate("G1").SetPlan(_noon, _noon.AddHours(1));
        await context.SaveChangesAsync(Ct);
        return context;
    }

    private static async Task<(string[] Pool, string[] Bars)> ShownAsync(AeroFlightDbContext context, FlightFilter filter)
    {
        var day = DateOnly.FromDateTime(_noon.UtcDateTime);
        var pool = await new GetUnassignedFlightsQueryHandler(context).HandleAsync(new GetUnassignedFlightsQuery("Gate", day, day, filter), Ct);
        var bars = await new GetGanttItemsQueryHandler(context, new GanttResourceColorTests.NoConfig()).HandleAsync(new GetGanttItemsQuery("Gate", day, day, filter), Ct);
        var numbers = await context.Set<ArrivalFlight>().ToDictionaryAsync(f => f.Id, f => f.FlightNumber, Ct);
        return ([.. pool.Select(i => i.FlightCode).Order()], [.. bars.Select(b => numbers[b.FlightId]).Order()]);
    }

    // The same pick the screen makes: what the box returns, normalised, as the filter.
    private static List<string>? Picked(IReadOnlyCollection<string> current, params string[] picked) =>
        AllSelection.ToFilter(AllSelection.Normalize(current, picked));

    public static TheoryData<string[]?, string[]?, string[], string[]> Matrix() => new()
    {
        { null, null, ["100", "101", "102", "103"], ["200", "201", "202", "203"] },
        { null, ["A"], ["100", "101", "102", "103"], ["200", "201", "202", "203"] },
        { ["T1"], ["A"], ["100", "101"], ["200", "201"] },
        { ["T1"], ["I", "A"], ["100", "101"], ["200", "201"] },
        { null, ["I"], ["100", "102"], ["200", "202"] },
        { ["T1"], ["I"], ["100"], ["200"] },
        { ["T2"], ["a"], ["102"], ["202"] },
    };

    [Theory]
    [MemberData(nameof(Matrix))]
    public async Task The_all_country_type_shows_every_bar_row_and_unassigned_flight(string[]? terminals, string[]? countryTypes, string[] pool, string[] bars)
    {
        await using var context = await ContextAsync($"{nameof(The_all_country_type_shows_every_bar_row_and_unassigned_flight)}-{terminals?.FirstOrDefault()}-{string.Join("", countryTypes ?? [])}");

        var shown = await ShownAsync(context, new FlightFilter(TerminalCodes: terminals, CountryTypes: countryTypes));

        Assert.Equal(pool, shown.Pool);
        Assert.Equal(bars, shown.Bars);
    }

    [Fact]
    public void The_all_country_type_is_no_filter_for_the_query_too()
    {
        Assert.True(new FlightFilter(CountryTypes: ["A"]).IsEmpty);
        Assert.False(new FlightFilter(CountryTypes: ["I"]).IsEmpty);
    }

    [Fact]
    public void The_filters_offer_one_All_and_not_the_all_country_type()
    {
        var rows = JsonSerializer.Deserialize<List<Dictionary<string, JsonElement>>>(
            """[{"code":"D","description":"Domestic"},{"code":"I","description":"International"},{"code":"A","description":"All"}]""")!;

        var options = AllSelection.WithoutAllCountryType(CodeSelectOption.FromRows(rows), o => o.Code);

        Assert.Equal(["D", "I"], options.Select(o => o.Code));
    }

    [Fact]
    public async Task Picking_All_after_a_value_widens_again_and_a_value_after_All_narrows_again_in_any_combination()
    {
        await using var context = await ContextAsync(nameof(Picking_All_after_a_value_widens_again_and_a_value_after_All_narrows_again_in_any_combination));
        List<string> terminal = [AllSelection.All], country = [AllSelection.All];
        FlightFilter Current() => new(TerminalCodes: AllSelection.ToFilter(terminal), CountryTypes: AllSelection.ToFilter(country));

        Assert.Equal(4, (await ShownAsync(context, Current())).Pool.Length);

        country = AllSelection.Normalize(country, [AllSelection.All, "I"]);
        Assert.Equal(["100", "102"], (await ShownAsync(context, Current())).Pool);

        terminal = AllSelection.Normalize(terminal, [AllSelection.All, "T1"]);
        Assert.Equal(["100"], (await ShownAsync(context, Current())).Pool);

        country = AllSelection.Normalize(country, ["I", AllSelection.All]);
        Assert.Equal(["100", "101"], (await ShownAsync(context, Current())).Pool);

        terminal = AllSelection.Normalize(terminal, ["T1", AllSelection.All]);
        Assert.Equal(["100", "101", "102", "103"], (await ShownAsync(context, Current())).Pool);

        country = AllSelection.Normalize(country, [AllSelection.All, "D"]);
        Assert.Equal(["101"], (await ShownAsync(context, Current())).Pool);

        Assert.Null(Picked(["D"], []));
    }
}
