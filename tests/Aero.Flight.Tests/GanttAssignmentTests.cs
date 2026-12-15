using Aero.Flight.Application.Resources;
using Aero.Flight.Domain.Ops;
using Aero.Flight.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aero.Flight.Tests;

public class GanttAssignmentTests
{
    private static readonly DateTimeOffset _noon = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task A_flight_with_only_a_placeholder_counter_is_unassigned_and_moves_to_the_chart_once_it_has_a_code()
    {
        var options = new DbContextOptionsBuilder<AeroFlightDbContext>()
            .UseInMemoryDatabase(nameof(A_flight_with_only_a_placeholder_counter_is_unassigned_and_moves_to_the_chart_once_it_has_a_code))
            .Options;
        await using var context = new AeroFlightDbContext(options);
        var flight = DepartureFlight.Create("TK", "TK300", _noon, "LHR", "D");
        context.Add(flight);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var placeholder = flight.AddCounter();
        placeholder.SetPlan(_noon.AddHours(-2), _noon);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var day = DateOnly.FromDateTime(_noon.UtcDateTime);

        var before = await new GetUnassignedFlightsQueryHandler(context).HandleAsync(new GetUnassignedFlightsQuery("Counter", day, day), CancellationToken.None);
        Assert.Contains(before, i => i.FlightId == flight.Id);

        var assigned = flight.AddCounter("101");
        assigned.SetPlan(_noon.AddHours(-2), _noon);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var after = await new GetUnassignedFlightsQueryHandler(context).HandleAsync(new GetUnassignedFlightsQuery("Counter", day, day), CancellationToken.None);
        var bars = await new GetGanttItemsQueryHandler(context, new GanttResourceColorTests.NoConfig()).HandleAsync(new GetGanttItemsQuery("Counter", day, day), CancellationToken.None);

        Assert.DoesNotContain(after, i => i.FlightId == flight.Id);
        Assert.Equal(["101"], bars.Select(b => b.ResourceCode));
    }
}
