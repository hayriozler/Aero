// The SQL text built here comes from fixed names in this file.
#pragma warning disable EF1002
using Aero.Flight.Application.OpsFlights.Validators;
using Aero.Flight.Contracts.Requests.Flights;
using Aero.Flight.Domain.Ops;
using Aero.Flight.Domain.SeasonalFlightSchedules;
using Aero.Flight.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Testcontainers.PostgreSql;

namespace Aero.Flight.Tests;

/// <summary>Both route airports of a flight are always set: filled from each other, or refused when both are missing.</summary>
public class RouteAirportsRequiredTests
{
    private static readonly DateTimeOffset _time = new(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("LHR", null, "LHR", "LHR")]
    [InlineData(null, "CDG", "CDG", "CDG")]
    [InlineData("LHR", "CDG", "LHR", "CDG")]
    public void Seasonal_flights_fill_a_missing_route_airport(string? first, string? second, string expectedFirst, string expectedSecond)
    {
        var arrival = SeasonalFlightScheduleArrivalFlight.Create("W26", "TK", "100", _time, _time, _time, "AAA", "D");
        var departure = SeasonalFlightScheduleDepartureFlight.Create("W26", "TK", "101", _time, _time, _time, "AAA", "D");
        arrival.UpdateOrigin(first, second);
        departure.UpdateDestination(first, second);

        Assert.Equal((expectedFirst, expectedSecond), (arrival.OriginAirportCode, arrival.PreviousAirportCode));
        Assert.Equal((expectedFirst, expectedSecond), (departure.DestinationAirportCode, departure.NextAirportCode));
    }

    [Fact]
    public void Seasonal_flights_with_neither_airport_are_refused()
    {
        Assert.Throws<MissingRouteAirportException>(() => SeasonalFlightScheduleArrivalFlight.Create("W26", "TK", "100", _time, _time, _time, null, "D"));
        Assert.Throws<MissingRouteAirportException>(() => SeasonalFlightScheduleDepartureFlight.Create("W26", "TK", "101", _time, _time, _time, " ", "D"));
        var arrival = SeasonalFlightScheduleArrivalFlight.Create("W26", "TK", "100", _time, _time, _time, "LHR", "D");
        Assert.Throws<MissingRouteAirportException>(() => arrival.UpdateOrigin("", null));
        Assert.Equal("LHR", arrival.OriginAirportCode);
    }

    [Theory]
    [InlineData("", null, false)]
    [InlineData(" ", " ", false)]
    [InlineData("", "CDG", true)]
    [InlineData("LHR", null, true)]
    public void The_create_and_edit_requests_ask_for_at_least_one_airport(string first, string? second, bool valid)
    {
        var arrival = new ArrivalCreateRequestValidator().Validate(new ArrivalCreateRequest("TK", "TK100", _time, first) { PreviousAirportCode = second });
        var departure = new DepartureCreateRequestValidator().Validate(new DepartureCreateRequest("TK", "TK101", _time, first) { NextAirportCode = second });
        var arrivalEdit = new UpdateArrivalFlightRequestValidator().Validate(new UpdateArrivalFlightRequest(_time, first, "J", "TK100", "SCH") { PreviousAirportCode = second });
        var departureEdit = new UpdateDepartureFlightRequestValidator().Validate(new UpdateDepartureFlightRequest(_time, first, "J", "TK101", "SCH") { NextAirportCode = second });

        Assert.Equal(valid, arrival.IsValid);
        Assert.Equal(valid, departure.IsValid);
        Assert.Equal(valid, arrivalEdit.IsValid);
        Assert.Equal(valid, departureEdit.IsValid);
        if (!valid)
        {
            Assert.Contains(arrival.Errors, e => e.ErrorMessage == "Give the origin or the previous airport.");
            Assert.Contains(departure.Errors, e => e.ErrorMessage == "Give the final destination or the next airport.");
            Assert.Contains(arrivalEdit.Errors, e => e.ErrorMessage == "Give the origin or the previous airport.");
            Assert.Contains(departureEdit.Errors, e => e.ErrorMessage == "Give the final destination or the next airport.");
        }
    }

    // Migration (Docker): the route migration sits just before the country type one.
    private const string _before = "20261214133218_ReplaceRoutingLegsWithNextAndFinal";
    private const string _routeMigration = "20261215111125_RequireFlightRouteAirports";

    [Fact]
    [Trait("Kind", "Postgres")]
    public async Task The_migration_fills_empty_airports_from_the_other_one_and_drops_the_empty_default()
    {
        await using var container = await StartAsync();
        await using var db = Context(container);
        await db.GetService<IMigrator>().MigrateAsync(_before, Ct);
        await InsertAsync(db, "ArrivalFlight", 1, "OriginAirportCode", "", "PreviousAirportCode", "LHR");
        await InsertAsync(db, "ArrivalFlight", 2, "OriginAirportCode", "ZMA", "PreviousAirportCode", "");
        await InsertAsync(db, "ArrivalFlight", 3, "OriginAirportCode", "ZMA", "PreviousAirportCode", "LHR");
        await InsertAsync(db, "DepartureFlight", 4, "DestinationAirportCode", "", "NextAirportCode", "LHR");
        await InsertAsync(db, "DepartureFlight", 5, "DestinationAirportCode", "ZMA", "NextAirportCode", "");
        await InsertAsync(db, "SeasonalFlightScheduleArrivalFlight", 6, "OriginAirportCode", "", "PreviousAirportCode", "LHR");
        await InsertAsync(db, "SeasonalFlightScheduleDepartureFlight", 7, "DestinationAirportCode", "ZMA", "NextAirportCode", "");

        await db.GetService<IMigrator>().MigrateAsync(_routeMigration, Ct);

        Assert.Equal(["LHR/LHR", "ZMA/ZMA", "ZMA/LHR"], await PairsAsync(db, "ArrivalFlight", "OriginAirportCode", "PreviousAirportCode"));
        Assert.Equal(["LHR/LHR", "ZMA/ZMA"], await PairsAsync(db, "DepartureFlight", "DestinationAirportCode", "NextAirportCode"));
        Assert.Equal(["LHR/LHR"], await PairsAsync(db, "SeasonalFlightScheduleArrivalFlight", "OriginAirportCode", "PreviousAirportCode"));
        Assert.Equal(["ZMA/ZMA"], await PairsAsync(db, "SeasonalFlightScheduleDepartureFlight", "DestinationAirportCode", "NextAirportCode"));
        Assert.Equal(0, await db.Database.SqlQueryRaw<long>(
            "SELECT count(*) AS \"Value\" FROM information_schema.columns WHERE table_schema = 'ops' AND column_name IN ('OriginAirportCode','PreviousAirportCode','DestinationAirportCode','NextAirportCode') AND column_default IS NOT NULL")
            .SingleAsync(Ct));
    }

    [Fact]
    [Trait("Kind", "Postgres")]
    public async Task A_flight_with_both_airports_empty_stops_the_migration_with_a_clear_message()
    {
        await using var container = await StartAsync();
        await using var db = Context(container);
        await db.GetService<IMigrator>().MigrateAsync(_before, Ct);
        await InsertAsync(db, "DepartureFlight", 1, "DestinationAirportCode", "", "NextAirportCode", "");
        await InsertAsync(db, "ArrivalFlight", 2, "OriginAirportCode", "ZMA", "PreviousAirportCode", "");

        var ex = await Assert.ThrowsAsync<PostgresException>(() => db.GetService<IMigrator>().MigrateAsync(_routeMigration, Ct));

        Assert.Contains("Cannot require the route airports", ex.MessageText);
        Assert.Contains("DepartureFlight: 1", ex.MessageText);
        Assert.DoesNotContain("ArrivalFlight: ", ex.MessageText);
    }

    private static async Task<List<string>> PairsAsync(DbContext db, string table, string first, string second) =>
        await db.Database.SqlQueryRaw<string>($"SELECT \"{first}\" || '/' || \"{second}\" AS \"Value\" FROM ops.\"{table}\" ORDER BY \"Id\"").ToListAsync(Ct);

    private static async Task InsertAsync(DbContext db, string table, int id, string firstColumn, string first, string secondColumn, string second)
    {
        var given = new Dictionary<string, string>
        {
            ["Id"] = id.ToString(),
            ["AirlineCode"] = "'TK'",
            ["FlightNumber"] = $"'TK{id}'",
            ["FlightDate"] = "'2026-12-02'",
            [firstColumn] = $"'{first}'",
            [secondColumn] = $"'{second}'",
        };
        var columns = await db.Database.SqlQueryRaw<string>(
            "SELECT column_name || ':' || data_type AS \"Value\" FROM information_schema.columns " +
            "WHERE table_schema = 'ops' AND table_name = {0} AND (column_name = ANY({1}) OR (is_nullable = 'NO' AND column_default IS NULL))",
            table, given.Keys.ToArray()).ToListAsync(Ct);
        var row = columns.Select(c => c.Split(':')).ToDictionary(c => c[0], c => given.GetValueOrDefault(c[0]) ?? c[1] switch
        {
            "boolean" => "false",
            "integer" or "bigint" or "smallint" or "numeric" => "0",
            "date" => "current_date",
            "timestamp with time zone" => "now()",
            _ => "''",
        });
        await db.Database.ExecuteSqlRawAsync($"INSERT INTO ops.\"{table}\" ({string.Join(", ", row.Keys.Select(k => $"\"{k}\""))}) VALUES ({string.Join(", ", row.Values)})", Ct);
    }

    private static AeroFlightDbContext Context(PostgreSqlContainer container)
    {
        var connection = new NpgsqlConnectionStringBuilder(container.GetConnectionString()) { Options = "-c session_replication_role=replica" }.ConnectionString;
        return new AeroFlightDbContext(new DbContextOptionsBuilder<AeroFlightDbContext>()
            .UseNpgsql(connection, npgsql => npgsql.MigrationsAssembly("Aero.Flight.Migrations")).Options);
    }

    private static async Task<PostgreSqlContainer> StartAsync()
    {
        try
        {
            Environment.SetEnvironmentVariable("TESTCONTAINERS_RYUK_DISABLED", "true");
            var container = new PostgreSqlBuilder("postgres:17-alpine").Build();
            await container.StartAsync(Ct);
            return container;
        }
        catch (Exception ex)
        {
            Assert.Skip("PostgreSQL container could not be started (is Docker running?): " + ex.Message);
            throw;
        }
    }
}
