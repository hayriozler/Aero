using Aero.TextMessageParser.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;

namespace Aero.TextMessageParser.Api.Tests.Infrastructure;

/// <summary>
/// One throw-away PostgreSQL container for the tests that need the real database: unique indexes, concurrent inserts,
/// ExecuteUpdate and the migrations. Tests skip themselves when Docker is not available.
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;

    public string? UnavailableReason { get; private set; }

    public async ValueTask InitializeAsync()
    {
        try
        {
            // The reaper container is only needed for crash cleanup; the fixture disposes the container itself.
            Environment.SetEnvironmentVariable("TESTCONTAINERS_RYUK_DISABLED", "true");
            _container = new PostgreSqlBuilder("postgres:17-alpine").Build();
            await _container.StartAsync();
        }
        catch (Exception ex)
        {
            UnavailableReason = "PostgreSQL container could not be started (is Docker running?): " + ex.Message;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_container is not null)
            await _container.DisposeAsync();
    }

    public void SkipIfUnavailable() => Assert.SkipWhen(UnavailableReason is not null, UnavailableReason ?? string.Empty);

    /// <summary>A new empty database in the container; returns its connection string.</summary>
    public async Task<string> CreateDatabaseAsync()
    {
        SkipIfUnavailable();
        var name = "t" + Guid.NewGuid().ToString("N");
        await using (var admin = new NpgsqlConnection(_container!.GetConnectionString()))
        {
            await admin.OpenAsync();
            await using var command = admin.CreateCommand();
            command.CommandText = $"CREATE DATABASE \"{name}\"";
            await command.ExecuteNonQueryAsync();
        }
        return new NpgsqlConnectionStringBuilder(_container.GetConnectionString()) { Database = name, Pooling = true, MaxPoolSize = 50 }.ConnectionString;
    }

    /// <summary>The production context, with the migrations assembly and history table the migrations project uses.</summary>
    public static TextMessageParserDbContext CreateContext(string connectionString) =>
        new(new DbContextOptionsBuilder<TextMessageParserDbContext>()
            .UseNpgsql(connectionString, npgsql => npgsql
                .MigrationsAssembly("Aero.TextMessageParser.Migrations")
                .MigrationsHistoryTable("MigrationHistory", "messages"))
            .Options);

    public async Task<string> CreateMigratedDatabaseAsync()
    {
        var connectionString = await CreateDatabaseAsync();
        await using var db = CreateContext(connectionString);
        await db.Database.MigrateAsync(TestContext.Current.CancellationToken);
        return connectionString;
    }
}
