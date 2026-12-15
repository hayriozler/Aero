using Aero.Flight.Application.OpsFlights.Queries;
using Aero.Flight.Domain.Ops;
using Aero.Flight.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aero.Flight.Tests;

public class OpsOverviewNextOnBlocksTests
{
    private static readonly DateTimeOffset _noon = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Next_on_blocks_lists_arrivals_not_on_blocks_and_not_cancelled_by_estimated_time()
    {
        var options = new DbContextOptionsBuilder<AeroFlightDbContext>()
            .UseInMemoryDatabase(nameof(Next_on_blocks_lists_arrivals_not_on_blocks_and_not_cancelled_by_estimated_time))
            .Options;
        await using var context = new AeroFlightDbContext(options);

        var landed = ArrivalFlight.Create("TK", "TK100", _noon, "LHR", "D");
        landed.RecordOnBlock(_noon);
        var cancelled = ArrivalFlight.Create("TK", "TK101", _noon, "FRA", "D");
        cancelled.Cancel(_noon);
        var late = ArrivalFlight.Create("TK", "TK102", _noon.AddMinutes(10), "CDG", "D");
        late.UpdateEta(_noon.AddMinutes(40));
        var next = ArrivalFlight.Create("TK", "TK103", _noon.AddMinutes(20), "AMS", "D");
        context.AddRange(landed, cancelled, late, next);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var overview = await new GetOpsOverviewQueryHandler(context)
            .HandleAsync(new GetOpsOverviewQuery(DateOnly.FromDateTime(_noon.UtcDateTime)), CancellationToken.None);

        Assert.Equal([next.Id, late.Id], overview.NextOnBlocks.Select(a => a.ArrivalFlightId));
        var lateRow = overview.NextOnBlocks[1];
        Assert.Equal("CDG", lateRow.OriginAirportCode);
        Assert.Equal(_noon.AddMinutes(40), lateRow.Eta);
    }
    [Fact]
    public async Task The_overview_carries_the_previous_and_next_airport_and_repeats_the_end_for_a_direct_flight()
    {
        var options = new DbContextOptionsBuilder<AeroFlightDbContext>()
            .UseInMemoryDatabase(nameof(The_overview_carries_the_previous_and_next_airport_and_repeats_the_end_for_a_direct_flight))
            .Options;
        await using var context = new AeroFlightDbContext(options);
        var viaStop = ArrivalFlight.Create("TK", "TK200", _noon, "JFK", "D", "LHR");
        var direct = ArrivalFlight.Create("TK", "TK201", _noon.AddMinutes(5), "AMS", "D");
        var departureViaStop = DepartureFlight.Create("TK", "TK300", _noon, "JFK", "D", "LHR");
        var directDeparture = DepartureFlight.Create("TK", "TK301", _noon.AddMinutes(5), "AMS", "D");
        context.AddRange(viaStop, direct, departureViaStop, directDeparture);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var overview = await new GetOpsOverviewQueryHandler(context)
            .HandleAsync(new GetOpsOverviewQuery(DateOnly.FromDateTime(_noon.UtcDateTime)), CancellationToken.None);

        Assert.Equal([("JFK", "LHR"), ("AMS", "AMS")], overview.NextOnBlocks.Select(a => (a.OriginAirportCode, a.PreviousAirportCode)));
        Assert.Equal([("JFK", "LHR"), ("AMS", "AMS")], overview.NextOffBlocks.Select(d => (d.DestinationAirportCode, d.NextAirportCode)));
    }
}
