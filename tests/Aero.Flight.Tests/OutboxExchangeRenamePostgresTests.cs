using Aero.Flight.Contracts.Topology;
using Aero.Flight.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Testcontainers.PostgreSql;

namespace Aero.Flight.Tests;

/// <summary>The migration that moves unsent outbox rows to the renamed exchanges (Docker).</summary>
[Trait("Kind", "Postgres")]
public class OutboxExchangeRenamePostgresTests
{
    private const string _before = "20261216085134_UniqueFlightPerDay";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Unsent_rows_move_to_the_new_exchanges_and_sent_rows_stay()
    {
        await using var container = await StartAsync();
        await using var db = new AeroFlightDbContext(new DbContextOptionsBuilder<AeroFlightDbContext>()
            .UseNpgsql(container.GetConnectionString(), npgsql => npgsql.MigrationsAssembly("Aero.Flight.Migrations")).Options);
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(_before, Ct);
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO ops."OutboxMessage" ("Exchange", "RoutingKey", "MessageType", "Payload", "OccurredAt", "PublishedAt", "Attempts")
            VALUES ('aeroflight.flights', 'a', 't', 'p', now(), NULL, 3),
                   ('aeroflight.metadata', 'b', 't', 'p', now(), NULL, 0),
                   ('aeroflight.flights', 'c', 't', 'p', now(), now(), 0),
                   ('aeroflight.metadata', 'd', 't', 'p', now(), now(), 0)
            """, Ct);

        await migrator.MigrateAsync(cancellationToken: Ct);

        var rows = await db.OutboxMessageSet.AsNoTracking().OrderBy(m => m.RoutingKey).Select(m => m.Exchange).ToListAsync(Ct);
        Assert.Equal([ExchangeNames.Events, ExchangeNames.MetadataEvents, "aeroflight.flights", "aeroflight.metadata"], rows);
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
