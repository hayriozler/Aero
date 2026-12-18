// The SQL text built here comes from fixed names in this file.
#pragma warning disable EF1002
using Aero.Flight.Infrastructure.Persistence;
using Aero.Flight.Migrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Testcontainers.PostgreSql;

namespace Aero.Flight.Tests;

/// <summary>The migration that makes the country type required fills old rows with the flight calculation, or fails clearly (Docker).</summary>
[Trait("Kind", "Postgres")]
public class CountryTypeBackfillTests
{
    private const string _before = "20261214133218_ReplaceRoutingLegsWithNextAndFinal";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Old_rows_get_the_country_type_of_their_route_and_the_column_becomes_required()
    {
        await using var container = await StartAsync();
        await using var db = Context(container);
        await db.GetService<IMigrator>().MigrateAsync(_before, Ct);
        await SeedReferenceDataAsync(db);
        await InsertFlightAsync(db, "ArrivalFlight", 1, "OriginAirportCode", "ZMA", "PreviousAirportCode", "LHR");
        await InsertFlightAsync(db, "ArrivalFlight", 2, "OriginAirportCode", "ZMA", "PreviousAirportCode", "ZMA");
        await InsertFlightAsync(db, "ArrivalFlight", 3, "OriginAirportCode", "LHR", "PreviousAirportCode", "LHR", "CountryType", "D");
        await InsertFlightAsync(db, "DepartureFlight", 4, "DestinationAirportCode", "LHR", "NextAirportCode", "ZMA");
        await InsertFlightAsync(db, "DepartureFlight", 5, "DestinationAirportCode", "ZMA", "NextAirportCode", "ZMA");
        await InsertFlightAsync(db, "SeasonalFlightScheduleArrivalFlight", 6, "OriginAirportCode", "ZMA", "PreviousAirportCode", "LHR");
        await InsertFlightAsync(db, "SeasonalFlightScheduleDepartureFlight", 7, "DestinationAirportCode", "ZMA", "NextAirportCode", "ZMA");

        await CountryTypeBackfill.RunBeforeAsync(db, NullLogger.Instance, Ct);
        await db.Database.MigrateAsync(Ct);

        Assert.Equal(["I", "D", "D"], await TypesAsync(db, "ArrivalFlight"));
        Assert.Equal(["I", "D"], await TypesAsync(db, "DepartureFlight"));
        Assert.Equal(["I"], await TypesAsync(db, "SeasonalFlightScheduleArrivalFlight"));
        Assert.Equal(["D"], await TypesAsync(db, "SeasonalFlightScheduleDepartureFlight"));
        Assert.Equal(4, await db.Database.SqlQueryRaw<long>(
            "SELECT count(*) AS \"Value\" FROM information_schema.columns WHERE table_schema = 'ops' AND column_name = 'CountryType' AND is_nullable = 'NO' AND table_name IN ('ArrivalFlight','DepartureFlight','SeasonalFlightScheduleArrivalFlight','SeasonalFlightScheduleDepartureFlight')")
            .SingleAsync(Ct));
    }

    [Fact]
    public async Task A_route_that_cannot_be_computed_stops_the_migration_with_a_clear_message()
    {
        await using var container = await StartAsync();
        await using var db = Context(container);
        await db.GetService<IMigrator>().MigrateAsync(_before, Ct);
        await SeedReferenceDataAsync(db);
        await InsertFlightAsync(db, "ArrivalFlight", 1, "OriginAirportCode", "ZZZ", "PreviousAirportCode", "ZZZ");

        var fill = await Assert.ThrowsAsync<InvalidOperationException>(() => CountryTypeBackfill.RunBeforeAsync(db, NullLogger.Instance, Ct));
        Assert.Contains("ArrivalFlight ZZZ/ZZZ (1 rows, e.g. id 1)", fill.Message);

        var direct = await Assert.ThrowsAsync<PostgresException>(() => db.Database.MigrateAsync(Ct));
        Assert.Contains("Cannot make CountryType required", direct.MessageText);
        Assert.Contains("ArrivalFlight: 1", direct.MessageText);
    }

    private static async Task<List<string>> TypesAsync(DbContext db, string table) =>
        await db.Database.SqlQueryRaw<string>($"SELECT \"CountryType\" AS \"Value\" FROM ops.\"{table}\" ORDER BY \"Id\"").ToListAsync(Ct);

    private static async Task SeedReferenceDataAsync(DbContext db)
    {
        await InsertAsync(db, "metadata", "CountryType", "Code", "'D'", "Severity", "1");
        await InsertAsync(db, "metadata", "CountryType", "Code", "'I'", "Severity", "60");
        await InsertAsync(db, "metadata", "Country", "Code", "'ZZ'", "CountryTypeCode", "'D'");
        await InsertAsync(db, "metadata", "Country", "Code", "'GB'", "CountryTypeCode", "'I'");
        await InsertAsync(db, "metadata", "Airport", "Code", "'ZMA'", "CountryCode", "'ZZ'");
        await InsertAsync(db, "metadata", "Airport", "Code", "'LHR'", "CountryCode", "'GB'");
    }

    private static Task InsertFlightAsync(DbContext db, string table, int id, params string[] values) =>
        InsertAsync(db, "ops", table, [.. new[] { "Id", id.ToString(), "AirlineCode", "'TK'", "FlightNumber", $"'TK{id}'", "FlightDate", "'2026-12-02'" }, .. values.Select((v, i) => i % 2 == 1 ? $"'{v}'" : v)]);

    private static AeroFlightDbContext Context(PostgreSqlContainer container)
    {
        // Replica mode skips the foreign keys, which this test does not seed in full.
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

    // Fills every column that needs a value with an empty one of its type; "values" (name, value pairs) sets the rest.
    private static Task InsertAsync(DbContext db, string schema, string table, params string[] values) => InsertCoreAsync(db, schema, table, values);

    private static async Task InsertCoreAsync(DbContext db, string schema, string table, string[] values)
    {
        var given = new Dictionary<string, string>();
        for (var i = 0; i < values.Length; i += 2)
            given[values[i]] = values[i + 1];

        var columns = await db.Database.SqlQueryRaw<string>(
            "SELECT column_name || ':' || data_type AS \"Value\" FROM information_schema.columns " +
            "WHERE table_schema = {0} AND table_name = {1} AND (column_name = ANY({2}) OR (is_nullable = 'NO' AND column_default IS NULL))",
            schema, table, given.Keys.ToArray()).ToListAsync(Ct);
        var row = columns.Select(c => c.Split(':')).ToDictionary(c => c[0], c => given.GetValueOrDefault(c[0]) ?? c[1] switch
        {
            "boolean" => "false",
            "integer" or "bigint" or "smallint" or "numeric" => "0",
            "date" => "current_date",
            "timestamp with time zone" => "now()",
            _ => "''",
        });
        await db.Database.ExecuteSqlRawAsync($"INSERT INTO {schema}.\"{table}\" ({string.Join(", ", row.Keys.Select(k => $"\"{k}\""))}) VALUES ({string.Join(", ", row.Values)})", Ct);
    }
}
