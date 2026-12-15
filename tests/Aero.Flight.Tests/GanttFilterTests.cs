using System.Text.Json;
using Aero.Flight.Application.OpsFlights.Queries;
using Aero.Flight.Application.Resources;
using Aero.Flight.Domain.Ops;
using Aero.Flight.Infrastructure.Persistence;
using Aero.Flight.Web.Services.Flights;
using Aero.Flight.Web.Shared;
using Microsoft.EntityFrameworkCore;

namespace Aero.Flight.Tests;

public class GanttFilterTests
{
    private static readonly DateTimeOffset _noon = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Terminal_and_country_type_narrow_both_the_bars_and_the_unassigned_list()
    {
        var options = new DbContextOptionsBuilder<AeroFlightDbContext>()
            .UseInMemoryDatabase(nameof(Terminal_and_country_type_narrow_both_the_bars_and_the_unassigned_list))
            .Options;
        await using var context = new AeroFlightDbContext(options);
        var flights = new[] { ("100", "T1", "I"), ("101", "T1", "D"), ("102", "T2", "I"), ("200", "T1", "I"), ("201", "T2", "D") }
            .Select(f =>
            {
                var flight = ArrivalFlight.Create("TK", f.Item1, _noon, "LHR", "D");
                flight.UpdateTerminal(f.Item2);
                flight.UpdateCountryType(f.Item3);
                return flight;
            })
            .ToList();
        context.AddRange(flights);
        await context.SaveChangesAsync(Ct);
        foreach (var flight in flights.Where(f => f.FlightNumber.StartsWith('2')))
            flight.AddGate("G1").SetPlan(_noon, _noon.AddHours(1));
        await context.SaveChangesAsync(Ct);
        var day = DateOnly.FromDateTime(_noon.UtcDateTime);
        var filter = new FlightFilter(TerminalCodes: ["t1"], CountryTypes: ["I"]);

        var pool = await new GetUnassignedFlightsQueryHandler(context).HandleAsync(new GetUnassignedFlightsQuery("Gate", day, day, filter), Ct);
        var bars = await new GetGanttItemsQueryHandler(context, new GanttResourceColorTests.NoConfig()).HandleAsync(new GetGanttItemsQuery("Gate", day, day, filter), Ct);

        Assert.Equal(["100"], pool.Select(i => i.FlightCode));
        Assert.Equal([flights[3].Id], bars.Select(b => b.FlightId));
    }

    [Fact]
    public void A_terminal_filter_drops_the_rows_of_other_terminals_only()
    {
        var resources = JsonSerializer.Deserialize<List<Dictionary<string, JsonElement>>>(
            """[{"code":"G1","terminalCode":"T1"},{"code":"G2","terminalCode":"T2"},{"code":"G3","terminalCode":null},{"code":"P1"}]""")!;

        Assert.Equal(["G1", "G2", "G3", "P1"], GanttRows.ResourceCodes(resources, null));
        Assert.Equal(["G1", "G3", "P1"], GanttRows.ResourceCodes(resources, ["t1"]));
    }

    [Fact]
    public void All_stands_for_no_filter_and_gives_way_to_a_picked_value()
    {
        Assert.Null(AllSelection.ToFilter(AllSelection.From(null)));
        Assert.Equal(["T1"], AllSelection.Normalize([AllSelection.All], [AllSelection.All, "T1"]));
        Assert.Equal([AllSelection.All], AllSelection.Normalize(["T1"], ["T1", AllSelection.All]));
        Assert.Equal([AllSelection.All], AllSelection.Normalize(["T1"], []));
    }

    [Fact]
    public async Task A_filter_set_on_the_Gantt_keeps_the_other_filters_and_reaches_the_query()
    {
        var state = new MovementsFilterState();
        await state.SetAsync(new MovementsFilter(Search: "100"));
        var changes = 0;
        state.Changed += () => { changes++; return Task.CompletedTask; };

        await state.SetAsync(state.Current with { TerminalCodes = ["T1"], CountryTypes = ["I"] });

        Assert.Equal(1, changes);
        Assert.Equal("search=100&terminalCode=T1&countryType=I", state.Current.Key);
    }

    [Fact]
    public void Options_are_labelled_with_code_and_description()
    {
        var rows = JsonSerializer.Deserialize<List<Dictionary<string, JsonElement>>>("""[{"code":"I","description":"International"},{"code":"T1"},{"description":"x"}]""")!;

        Assert.Equal([new CodeSelectOption("I", "I — International"), new CodeSelectOption("T1", "T1")], CodeSelectOption.FromRows(rows));
    }
}
