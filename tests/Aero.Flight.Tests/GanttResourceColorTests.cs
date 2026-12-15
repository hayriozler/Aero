using Aero.Flight.Application.OpsFlights.Queries;
using Aero.Flight.Application.Resources;
using Aero.Flight.Domain.Metadatas;
using Aero.Flight.Domain.Ops;
using Aero.Flight.Infrastructure.Persistence;
using Aero.Shared.Application.Managers;
using Microsoft.EntityFrameworkCore;

namespace Aero.Flight.Tests;

public class GanttResourceColorTests
{
    private static readonly DateTimeOffset _noon = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Open_and_closed_counters_get_their_colors_and_others_the_neutral_one()
    {
        var options = new DbContextOptionsBuilder<AeroFlightDbContext>()
            .UseInMemoryDatabase(nameof(Open_and_closed_counters_get_their_colors_and_others_the_neutral_one))
            .Options;
        await using var context = new AeroFlightDbContext(options);

        AddStatus(context, "A", isOpen: false, isClose: false);
        AddStatus(context, "O", isOpen: true, isClose: false);
        AddStatus(context, "C", isOpen: false, isClose: true);

        var flight = DepartureFlight.Create("TK", "TK200", _noon, "LHR", "D");
        context.Add(flight);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        foreach (var (code, status) in new[] { ("101", "O"), ("102", "C"), ("103", "A") })
        {
            var counter = flight.AddCounter(code);
            counter.SetPlan(_noon, _noon.AddHours(2));
            counter.UpdateStatus(status);
        }

        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var config = new FakeConfig(new() { ["Gantt.Resource.OpenColor"] = "#00ff00", ["Gantt.Resource.ClosedColor"] = "red;evil" });
        var items = await new GetGanttItemsQueryHandler(context, config)
            .HandleAsync(new GetGanttItemsQuery("Counter", DateOnly.FromDateTime(_noon.UtcDateTime), DateOnly.FromDateTime(_noon.UtcDateTime)), CancellationToken.None);

        var byCode = items.ToDictionary(i => i.ResourceCode);
        Assert.Equal(("Open", "#00ff00"), (byCode["101"].State, byCode["101"].Color));
        Assert.Equal(("Closed", "#dc2626"), (byCode["102"].State, byCode["102"].Color));
        Assert.Equal(("Other", "#64748b"), (byCode["103"].State, byCode["103"].Color));
    }

    [Fact]
    public async Task The_gantt_shows_only_the_days_asked_for_and_the_flights_the_movements_filter_keeps()
    {
        var options = new DbContextOptionsBuilder<AeroFlightDbContext>()
            .UseInMemoryDatabase(nameof(The_gantt_shows_only_the_days_asked_for_and_the_flights_the_movements_filter_keeps))
            .Options;
        await using var context = new AeroFlightDbContext(options);

        var today = DepartureFlight.Create("TK", "TK300", _noon, "LHR", "D");
        var otherAirline = DepartureFlight.Create("KL", "KL301", _noon, "AMS", "D");
        var nextWeek = DepartureFlight.Create("TK", "TK302", _noon.AddDays(7), "LHR", "D");
        context.AddRange(today, otherAirline, nextWeek);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        foreach (var (flight, gateCode) in new[] { (today, "G1"), (otherAirline, "G2"), (nextWeek, "G3") })
            flight.AddGate(gateCode).SetPlan(flight.Std, flight.Std.AddHours(1));
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var handler = new GetGanttItemsQueryHandler(context, new FakeConfig([]));
        var day = DateOnly.FromDateTime(_noon.UtcDateTime);

        var all = await handler.HandleAsync(new GetGanttItemsQuery("Gate", day, day), CancellationToken.None);
        var filtered = await handler.HandleAsync(
            new GetGanttItemsQuery("Gate", day, day, new FlightFilter(AirlineCode: "tk")), CancellationToken.None);
        var arrivalsOnly = await handler.HandleAsync(
            new GetGanttItemsQuery("Gate", day, day, new FlightFilter(Directions: ["Arrival"])), CancellationToken.None);

        Assert.Equal(["G1", "G2"], all.Select(i => i.ResourceCode).Order());
        Assert.Equal(["G1"], filtered.Select(i => i.ResourceCode));
        Assert.Empty(arrivalsOnly);
    }

    private static void AddStatus(AeroFlightDbContext context, string code, bool isOpen, bool isClose)
    {
        var status = (CounterStatus)Activator.CreateInstance(typeof(CounterStatus), nonPublic: true)!;
        context.Add(status);
        var entry = context.Entry(status);
        entry.Property(s => s.Code).CurrentValue = code;
        entry.Property(s => s.IsOpenValue).CurrentValue = isOpen;
        entry.Property(s => s.IsCloseValue).CurrentValue = isClose;
    }

    internal sealed class NoConfig() : FakeConfig([]);

    internal class FakeConfig(Dictionary<string, string> values) : IAeroConfigManager
    {
        public Task<string?> GetAsync(string configurationName, CancellationToken ct) =>
            Task.FromResult(values.GetValueOrDefault(configurationName));

        public Task<int> GetIntAsync(string configurationName, int fallback, CancellationToken ct) => Task.FromResult(fallback);
        public Task SetAsync(string configurationName, string value, CancellationToken ct) => Task.CompletedTask;

        public Task<IReadOnlyDictionary<string, string>> GetByPrefixAsync(string prefix, CancellationToken ct) =>
            Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string>());
    }
}
