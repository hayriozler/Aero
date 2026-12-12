using Aero.Scanner.Infrastructure;
using Aero.Shared.Messaging;
using Aero.Shared.Messaging.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Testcontainers.PostgreSql;

namespace Aero.Scanner.Tests.TextMessageParser;

/// <summary>One throw-away PostgreSQL container for the tests that need the real Scanner schema. Tests skip themselves without Docker.</summary>
public sealed class ScannerPostgresFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    public string? UnavailableReason { get; private set; }

    public async ValueTask InitializeAsync()
    {
        try
        {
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

    /// <summary>A new database migrated with the real Scanner migrations; returns its connection string.</summary>
    public async Task<string> CreateMigratedDatabaseAsync()
    {
        Assert.SkipWhen(UnavailableReason is not null, UnavailableReason ?? string.Empty);
        var name = "t" + Guid.NewGuid().ToString("N");
        await using (var admin = new NpgsqlConnection(_container!.GetConnectionString()))
        {
            await admin.OpenAsync();
            await using var command = admin.CreateCommand();
            command.CommandText = $"CREATE DATABASE \"{name}\"";
            await command.ExecuteNonQueryAsync();
        }
        var cs = new NpgsqlConnectionStringBuilder(_container.GetConnectionString()) { Database = name }.ConnectionString;
        await using var db = CreateContext(cs);
        await db.Database.MigrateAsync(TestContext.Current.CancellationToken);
        return cs;
    }

    /// <summary>The inbox store on a context of <see cref="CreateContext"/>.</summary>
    public static IInboxStore Inbox(AeroScanDataContext db) =>
        new ServiceCollection().AddSingleton(db).AddInbox<AeroScanDataContext>().BuildServiceProvider().GetRequiredService<IInboxStore>();

    public static AeroScanDataContext CreateContext(string connectionString) =>
        new(new DbContextOptionsBuilder<AeroScanDataContext>()
            .UseNpgsql(connectionString, npgsql => npgsql
                .MigrationsAssembly("Aero.Scanner.Migrations")
                .MigrationsHistoryTable("MigrationHistory", "references"))
            .Options);
}
