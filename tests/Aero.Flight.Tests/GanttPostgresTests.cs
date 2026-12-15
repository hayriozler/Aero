using Aero.Flight.Application.OpsFlights.Queries;
using Aero.Flight.Application.Resources;
using Aero.Flight.Domain.Ops;
using Aero.Flight.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;

namespace Aero.Flight.Tests;

// The Gantt queries on a real PostgreSQL, where the in-memory provider would hide a query it cannot translate (Docker).
[Trait("Kind", "Postgres")]
public class GanttPostgresTests
{
    private static readonly DateTimeOffset _noon = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Every_resource_type_shows_its_bars_with_no_filter_and_with_each_filter()
    {
        PostgreSqlContainer container;
        try
        {
            Environment.SetEnvironmentVariable("TESTCONTAINERS_RYUK_DISABLED", "true");
            container = new PostgreSqlBuilder("postgres:17-alpine").Build();
            await container.StartAsync(Ct);
        }
        catch (Exception ex)
        {
            Assert.Skip("PostgreSQL container could not be started (is Docker running?): " + ex.Message);
            return;
        }

        await using var _ = container;
        var connection = new NpgsqlConnectionStringBuilder(container.GetConnectionString()) { Options = "-c session_replication_role=replica" }.ConnectionString;
        await using var context = new AeroFlightDbContext(new DbContextOptionsBuilder<AeroFlightDbContext>().UseNpgsql(connection).Options);
        await context.Database.EnsureCreatedAsync(Ct);

        // 1 arrival and 1 departure on T1/I, 1 of each on T2/D, 1 of each with no terminal.
        foreach (var (terminal, countryType, number) in new (string?, string?, string)[] { ("T1", "I", "1"), ("T2", "D", "2"), (null, null, "3") })
        {
            var arrival = ArrivalFlight.Create("TK", "10" + number, _noon, "LHR", "D");
            var departure = DepartureFlight.Create("TK", "20" + number, _noon.AddHours(2), "LHR", "D");
            foreach (OpsFlight flight in new OpsFlight[] { arrival, departure })
            {
                if (terminal is not null) flight.UpdateTerminal(terminal);
                if (countryType is not null) flight.UpdateCountryType(countryType);
            }

            context.AddRange(arrival, departure);
            await context.SaveChangesAsync(Ct);
            var window = (_noon, _noon.AddHours(1));
            arrival.AddGate("G" + number).SetPlan(window.Item1, window.Item2);
            arrival.AddBelt("B" + number).SetPlan(window.Item1, window.Item2);
            arrival.AddParkPosition(window.Item1, window.Item2).AssignParkPosition("P" + number);
            departure.AddGate("G" + number).SetPlan(window.Item1, window.Item2);
            departure.AddBelt("B" + number).SetPlan(window.Item1, window.Item2);
            departure.AddCounter("C" + number).SetPlan(window.Item1, window.Item2);
            await context.SaveChangesAsync(Ct);
        }

        var day = DateOnly.FromDateTime(_noon.UtcDateTime);
        async Task<int> BarsAsync(string type, FlightFilter? filter) => (await new GetGanttItemsQueryHandler(context, new GanttResourceColorTests.NoConfig())
            .HandleAsync(new GetGanttItemsQuery(type, day, day, filter), Ct)).Count;

        // Gate: both legs of 3 flights; counter: departures; belts: one leg each; park position: arrivals.
        var expected = new Dictionary<string, int> { ["Gate"] = 6, ["Counter"] = 3, ["ArrivalBelt"] = 3, ["DepartureBelt"] = 3, ["ParkPosition"] = 3 };
        foreach (var (type, all) in expected)
        {
            Assert.Equal(all, await BarsAsync(type, null));
            Assert.Equal(all, await BarsAsync(type, FlightFilter.None));
            Assert.Equal(all, await BarsAsync(type, new FlightFilter(CountryTypes: ["A"])));
            Assert.Equal(all / 3 * 2, await BarsAsync(type, new FlightFilter(TerminalCodes: ["T1", "T2"], CountryTypes: ["A"])));
            Assert.Equal(all / 3, await BarsAsync(type, new FlightFilter(TerminalCodes: ["T1"])));
            Assert.Equal(all / 3, await BarsAsync(type, new FlightFilter(CountryTypes: ["I"])));
            Assert.Equal(all / 3, await BarsAsync(type, new FlightFilter(TerminalCodes: ["T1"], CountryTypes: ["I"])));
            Assert.Equal(0, await BarsAsync(type, new FlightFilter(TerminalCodes: ["T1"], CountryTypes: ["D"])));
            Assert.Equal(all / 3 * 2, await BarsAsync(type, new FlightFilter(CountryTypes: ["D"])));
        }
    }
}
