using Aero.Scanner.Application.Flights;
using Aero.Scanner.Application.TextMessages;
using Aero.Scanner.Application.TextMessages.Handlers;
using Aero.Scanner.Application.Tracking;
using Aero.Scanner.Infrastructure;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Contracts.Tenancy;
using Aero.Shared.Messaging;
using Aero.Shared.Messaging.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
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

    /// <summary>The recorder of a tenant at this home airport.</summary>
    public static TrackingRecorder Recorder(AeroScanDataContext db, string homeAirport = "AYT", TimeProvider? clock = null)
    {
        var tenant = new StationTenant(homeAirport);
        return new(db, tenant, tenant, clock ?? TimeProvider.System, NullLogger<TrackingRecorder>.Instance);
    }

    public static ParsedMessageApplier Applier(AeroScanDataContext db) =>
        new(db, Recorder(db), Zone(), NullLogger<ParsedMessageApplier>.Instance);

    /// <summary>What the handlers of an applier share.</summary>
    public static BrsOperations Operations(AeroScanDataContext db) => new(db, Recorder(db), Zone(), NullLogger.Instance);

    // The test tenant has no time zone setting, so local times are UTC.
    private static TenantTimeZone Zone() => new(new StationTenant("AYT"), NullLogger<TenantTimeZone>.Instance);

    private sealed class StationTenant(string homeAirport) : ITenantContext, ITenantStore
    {
        private readonly TenantInfo _tenant = new("AYT", "AYT", homeAirport, true, []);

        public string TenantId => _tenant.Id;
        public bool IsResolved => true;
        public string? GetSettingValue(string key) => null;
        public Task<string?> GetSettingValueAsync(string key, CancellationToken cancellationToken = default) => Task.FromResult<string?>(null);
        public void Set(TenantInfo tenant) => throw new NotSupportedException();
        public Task<TenantInfo?> FindAsync(string tenantId, CancellationToken ct = default) => Task.FromResult<TenantInfo?>(_tenant);
        public Task<IReadOnlyList<TenantInfo>> GetActiveTenantsAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<TenantInfo>>([_tenant]);
        public void Invalidate() { }
    }

    public static AeroScanDataContext CreateContext(string connectionString) =>
        new(new DbContextOptionsBuilder<AeroScanDataContext>()
            .UseNpgsql(connectionString, npgsql => npgsql
                .MigrationsAssembly("Aero.Scanner.Migrations")
                .MigrationsHistoryTable("MigrationHistory", "references"))
            .Options);
}
