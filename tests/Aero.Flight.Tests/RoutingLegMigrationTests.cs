using Aero.Flight.Domain.Ops;
using Aero.Flight.Domain.SeasonalFlightSchedules;
using Aero.Flight.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Testcontainers.PostgreSql;

namespace Aero.Flight.Tests;

/// <summary>The migration that replaced the routing legs must carry them into the airport columns (Docker).</summary>
[Trait("Kind", "Postgres")]
public class RoutingLegMigrationTests
{
    private const string _before = "20261205111254_MoveTimezonesToTenantCatalog";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Legs_become_the_stop_and_end_airports_and_come_back_on_the_way_down()
    {
        await using var container = await StartAsync();
        // Replica mode skips the metadata foreign keys, which this test does not seed.
        var connection = new NpgsqlConnectionStringBuilder(container.GetConnectionString()) { Options = "-c session_replication_role=replica" }.ConnectionString;
        await using var db = new AeroFlightDbContext(new DbContextOptionsBuilder<AeroFlightDbContext>()
            .UseNpgsql(connection, npgsql => npgsql.MigrationsAssembly("Aero.Flight.Migrations")).Options);
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(_before, Ct);

        await ExecuteAsync(db, "INSERT INTO metadata.\"CountryType\" (\"Code\", \"Description\", \"Severity\") VALUES ('D', 'Domestic', 1)");

        // Rows as the version before the migration stored them.
        const string flights = "'AirlineCode', 'TK', 'FlightDate', '2026-12-02', 'CountryType', 'D', 'Id'";
        foreach (var (table, id) in new[] { ("ArrivalFlight", 1), ("DepartureFlight", 2), ("DepartureFlight", 3),
                     ("SeasonalFlightScheduleArrivalFlight", 4), ("SeasonalFlightScheduleDepartureFlight", 5) })
            await InsertAsync(db, table, $"{flights}, {id}, 'FlightNumber', '{id}'");
        await ExecuteAsync(db, """
            UPDATE ops."SeasonalFlightScheduleArrivalFlight" SET "OriginAirportCode" = 'JFK';
            UPDATE ops."SeasonalFlightScheduleDepartureFlight" SET "DestinationAirportCode" = 'JFK';
            INSERT INTO ops."ArrivalRouting" ("FlightId", "Code", "LegNumber") VALUES (1, 'JFK', 0), (1, 'LHR', 1), (1, 'CDG', 2);
            INSERT INTO ops."DepartureRouting" ("FlightId", "Code", "LegNumber") VALUES (2, 'AMS', 0);
            INSERT INTO ops."DepartureRouting" ("FlightId", "Code", "LegNumber") VALUES (3, 'SIN', 3), (3, 'DXB', 2), (3, 'SYD', 0);
            INSERT INTO ops."SeasonalFlightScheduleDepartureFlightRouting"
                ("SeasonalFlightScheduleFlightId", "AirportCode", "LegNumber", "DirectionCode", "CreatedAt", "CreatedBy")
            VALUES (5, 'DXB', 2, '', now(), 'test'), (5, 'LHR', 1, '', now(), 'test');
            """);

        await migrator.MigrateAsync(cancellationToken: Ct);

        db.ChangeTracker.Clear();
        var arrived = await db.Set<ArrivalFlight>().SingleAsync(Ct);
        Assert.Equal(("JFK", "LHR"), (arrived.OriginAirportCode, arrived.PreviousAirportCode));
        var departures = await db.Set<DepartureFlight>().OrderBy(f => f.Id).ToListAsync(Ct);
        Assert.Equal(("AMS", "AMS"), (departures[0].DestinationAirportCode, departures[0].NextAirportCode));
        Assert.Equal(("SYD", "DXB"), (departures[1].DestinationAirportCode, departures[1].NextAirportCode));
        Assert.Equal("JFK", (await db.Set<SeasonalFlightScheduleArrivalFlight>().SingleAsync(Ct)).PreviousAirportCode);
        Assert.Equal("LHR", (await db.Set<SeasonalFlightScheduleDepartureFlight>().SingleAsync(Ct)).NextAirportCode);
        Assert.Equal(0, await CountAsync(db, "SELECT count(*) AS \"Value\" FROM information_schema.tables WHERE table_name LIKE '%Routing'"));

        await migrator.MigrateAsync(_before, Ct);

        Assert.Equal(2, await CountAsync(db, "SELECT count(*) AS \"Value\" FROM ops.\"ArrivalRouting\""));
        Assert.Equal(3, await CountAsync(db, "SELECT count(*) AS \"Value\" FROM ops.\"DepartureRouting\""));
        Assert.Equal(1, await CountAsync(db, "SELECT count(*) AS \"Value\" FROM ops.\"SeasonalFlightScheduleDepartureFlightRouting\""));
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

    // Fills every column that needs a value with an empty one of its type; "values" (name, value pairs) sets the rest.
    private static async Task InsertAsync(DbContext db, string table, string values)
    {
        var parts = values.Split(", ");
        var given = new Dictionary<string, string>();
        for (var i = 0; i < parts.Length; i += 2)
            given[parts[i].Trim('\'')] = parts[i + 1];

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
        await ExecuteAsync(db, $"INSERT INTO ops.\"{table}\" ({string.Join(", ", row.Keys.Select(k => $"\"{k}\""))}) VALUES ({string.Join(", ", row.Values)})");
    }

    private static Task ExecuteAsync(DbContext db, string sql) => db.Database.ExecuteSqlRawAsync(sql, Ct);

    private static Task<long> CountAsync(DbContext db, string sql) => db.Database.SqlQueryRaw<long>(sql).SingleAsync(Ct);
}
