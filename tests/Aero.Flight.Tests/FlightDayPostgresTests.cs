using Aero.Flight.Application.OpsFlights;
using Aero.Flight.Application.OpsFlights.Commands;
using Aero.Flight.Application.Rules;
using Aero.Flight.Domain.Ops;
using Aero.Flight.Domain.Rules;
using Aero.Flight.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Testcontainers.PostgreSql;

namespace Aero.Flight.Tests;

/// <summary>The unique index per flight date and the migration that moves the dates to the station day (Docker).</summary>
[Trait("Kind", "Postgres")]
public class FlightDayPostgresTests
{
    private const string _before = "20261215111126_RequireFlightCountryType";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_migration_lists_duplicates_and_changes_nothing_until_they_are_gone()
    {
        await using var container = await StartAsync();
        await using var db = Context(container);
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(_before, Ct);
        await SetZoneAsync(db, "Europe/Istanbul");
        // As the version before stored them: the FlightDate is the UTC day, so the index let both in.
        await InsertAsync(db, "ArrivalFlight", 1, "TK 100", "Sta", "2026-12-15 23:15Z");
        await InsertAsync(db, "ArrivalFlight", 2, "tk100", "Sta", "2026-12-16 17:50Z", "9Y");
        await InsertAsync(db, "DepartureFlight", 3, "TK 100", "Std", "2026-12-16 17:50Z");
        // A daily late flight: each new date is the old date of the next one.
        for (var day = 1; day <= 3; day++)
            await InsertAsync(db, "DepartureFlight", 10 + day, "TK 200", "Std", $"2026-12-0{day} 23:00Z");
        const string utcDates = "SELECT count(*) AS \"Value\" FROM ops.\"DepartureFlight\" WHERE \"FlightDate\" = (\"Std\" AT TIME ZONE 'UTC')::date";

        var error = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(cancellationToken: Ct));

        Assert.Equal(PostgresErrorCodes.UniqueViolation, error.SqlState);
        Assert.Contains("arrival TK100 on 2026-12-16", error.MessageText);
        Assert.Contains("id 1 \"TK 100\" airline TK at 02:15", error.MessageText);
        Assert.Contains("id 2 \"tk100\" airline 9Y at 20:50", error.MessageText);
        Assert.DoesNotContain("departure", error.MessageText);
        Assert.Equal(4, await CountAsync(db, utcDates));
        Assert.NotEmpty(await db.Database.GetPendingMigrationsAsync(Ct));

        await ExecuteAsync(db, "DELETE FROM ops.\"ArrivalFlight\" WHERE \"Id\" = 2");
        await migrator.MigrateAsync(cancellationToken: Ct);

        Assert.Equal(1, await CountAsync(db, "SELECT count(*) AS \"Value\" FROM ops.\"ArrivalFlight\" WHERE \"FlightDate\" = '2026-12-16' AND \"Sta\" = '2026-12-15 23:15Z'"));
        Assert.Equal(3, await CountAsync(db, "SELECT count(*) AS \"Value\" FROM ops.\"DepartureFlight\" WHERE \"FlightNumber\" = 'TK 200' AND \"FlightDate\" = (\"Std\" AT TIME ZONE 'UTC')::date + 1"));
        Assert.Equal(0, await CountAsync(db, "SELECT count(*) AS \"Value\" FROM ops.\"OutboxMessage\""));
    }

    [Fact]
    public async Task The_index_allows_one_flight_per_number_direction_and_date()
    {
        await using var container = await StartAsync();
        await using var db = Context(container);
        await db.Database.MigrateAsync(Ct);

        await InsertAsync(db, "ArrivalFlight", 1, "TK 100", "Sta", "2026-12-16 02:15Z");
        await RefusedAsync(() => InsertAsync(db, "ArrivalFlight", 2, "TK 100", "Sta", "2026-12-16 20:50Z"));
        await InsertAsync(db, "DepartureFlight", 3, "TK 100", "Std", "2026-12-16 20:50Z");
        await RefusedAsync(() => InsertAsync(db, "DepartureFlight", 4, "TK 100", "Std", "2026-12-16 02:15Z"));
        await InsertAsync(db, "ArrivalFlight", 5, "TK 100", "Sta", "2026-12-17 20:50Z");
        await InsertAsync(db, "ArrivalFlight", 6, "TK 101", "Sta", "2026-12-16 20:50Z");
        // Neither another airline code nor case and spacing make it another flight.
        await RefusedAsync(() => InsertAsync(db, "ArrivalFlight", 7, "tk101", "Sta", "2026-12-16 09:00Z", "9Y"));
        // An estimated time on another day changes nothing.
        await ExecuteAsync(db, "UPDATE ops.\"ArrivalFlight\" SET \"Eta\" = '2026-12-17 08:00Z' WHERE \"Id\" = 1");
        await RefusedAsync(() => InsertAsync(db, "ArrivalFlight", 8, "TK 100", "Sta", "2026-12-16 09:00Z"));
    }

    // Another request stores the same flight between the check and the save.
    private sealed class Competes(Func<Task> insert) : IRuleEngine
    {
        public async Task EvaluateAsync(RuleTrigger trigger, OpsFlight flight, CancellationToken ct)
        {
            if (trigger == RuleTrigger.ArrivalCreated)
                await insert();
        }
    }

    [Fact]
    public async Task The_service_checks_in_sql_and_reports_a_lost_race_as_a_duplicate()
    {
        await using var container = await StartAsync();
        await using var db = Context(container);
        await db.Database.MigrateAsync(Ct);
        await FlightServices.SeedAsync(db);
        await SetZoneAsync(db, "Europe/Istanbul");
        var sta = new DateTimeOffset(2026, 12, 16, 17, 50, 0, TimeSpan.Zero);
        var service = new FlightCreationService(db,
            new Competes(() => InsertAsync(db, "ArrivalFlight", 900, "TK 100", "Sta", "2026-12-16 10:00Z")),
            new FlightCountryTypeResolver(db), new FlightAutoLinker(db), null!);

        var (raced, _) = await service.CreateArrivalAsync(new("TK", "TK 100", sta, "LHR"), Ct);
        var (found, _) = await FlightServices.Creation(db).CreateArrivalAsync(new("TK", "tk100", sta, "LHR"), Ct);
        var (next, _) = await FlightServices.Creation(db).CreateArrivalAsync(new("TK", "TK 101", sta, "LHR"), Ct);

        Assert.Equal(CreateFlightOutcome.DuplicateFlight, raced);
        Assert.Equal(CreateFlightOutcome.DuplicateFlight, found);
        Assert.Equal(CreateFlightOutcome.Created, next);
    }

    // Replica mode skips the metadata foreign keys, which these tests mostly do not seed.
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

    private static Task SetZoneAsync(DbContext db, string zone) => ExecuteAsync(db,
        $"INSERT INTO ops.\"AeroConfiguration\" (\"ConfigurationName\", \"Value\", \"ConfigType\", \"IsVisible\", \"IsUpdateable\", \"CreatedAt\", \"CreatedBy\") VALUES ('Display.TimeZone', '{zone}', 'string', true, true, now(), 'test')");

    // Fills every column that needs a value with an empty one of its type. FlightDate is the UTC day, as old rows have it.
    private static async Task InsertAsync(DbContext db, string table, long id, string number, string timeColumn, string time, string airline = "TK")
    {
        var given = new Dictionary<string, string>
        {
            ["Id"] = $"{id}",
            ["AirlineCode"] = $"'{airline}'",
            ["FlightNumber"] = $"'{number}'",
            [timeColumn] = $"'{time}'",
            ["FlightDate"] = $"'{time[..10]}'",
            ["CountryType"] = "'I'",
            ["StatusCode"] = "'SCH'",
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
        await ExecuteAsync(db, $"INSERT INTO ops.\"{table}\" ({string.Join(", ", row.Keys.Select(k => $"\"{k}\""))}) VALUES ({string.Join(", ", row.Values)})");
    }

    private static async Task RefusedAsync(Func<Task> write)
    {
        var error = await Assert.ThrowsAsync<PostgresException>(write);
        Assert.Equal(PostgresErrorCodes.UniqueViolation, error.SqlState);
    }

    private static Task ExecuteAsync(DbContext db, string sql) => db.Database.ExecuteSqlRawAsync(sql, Ct);

    private static Task<long> CountAsync(DbContext db, string sql) => db.Database.SqlQueryRaw<long>(sql).SingleAsync(Ct);
}
