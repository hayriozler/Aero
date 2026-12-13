using System.Collections.Concurrent;
using System.Text.Json;
using Aero.Shared.Contracts.Messaging;
using Aero.Shared.Infrastructure.Persistence;
using Aero.Shared.Messaging.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using Testcontainers.PostgreSql;

namespace Aero.Shared.Messaging.Tests;

/// <summary>One throw-away PostgreSQL container. Tests skip themselves without Docker.</summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    private string? _unavailableReason;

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
            _unavailableReason = "PostgreSQL container could not be started (is Docker running?): " + ex.Message;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_container is not null)
            await _container.DisposeAsync();
    }

    /// <summary>A new database with the tables of <see cref="TestContextDb"/>.</summary>
    public async Task<string> CreateDatabaseAsync()
    {
        Assert.SkipWhen(_unavailableReason is not null, _unavailableReason ?? string.Empty);
        var name = "t" + Guid.NewGuid().ToString("N");
        var connectionString = new NpgsqlConnectionStringBuilder(_container!.GetConnectionString()) { Database = name, MaxPoolSize = 20 }.ConnectionString;
        await using var db = new TestContextDb(new DbContextOptionsBuilder<TestContextDb>().UseNpgsql(connectionString).Options);
        await db.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
        return connectionString;
    }
}

/// <summary>A service's context: its own data plus the inbox.</summary>
public sealed class TestContextDb(DbContextOptions<TestContextDb> options) : DbContext(options)
{
    public DbSet<Effect> Effects => Set<Effect>();
    public DbSet<InboxMessage> Inbox => Set<InboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.AddInbox();
        modelBuilder.Entity<Effect>();
    }
}

/// <summary>What a handler wrote. No unique index, so handling twice shows.</summary>
public sealed class Effect
{
    public long Id { get; set; }
    public required string Name { get; set; }
}

public sealed class ManualClock : TimeProvider
{
    private DateTimeOffset _now = new(2026, 12, 12, 10, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now += by;
}

internal sealed class CapturingLoggerProvider(ConcurrentQueue<string> lines) : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName) => new Capture(categoryName, lines);

    public void Dispose() { }

    private sealed class Capture(string category, ConcurrentQueue<string> lines) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => category.StartsWith("Aero.", StringComparison.Ordinal);

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
                lines.Enqueue(formatter(state, exception) + exception);
        }
    }
}

/// <summary>A tenant database, the registrations of a host and a handler whose behaviour the test decides.</summary>
public sealed class InboxTestHost : IAsyncDisposable
{
    public const string Source = "parser";
    public const string Type = "test.message";

    private readonly ServiceProvider _provider;

    public ManualClock Clock { get; } = new();

    /// <summary>By default every message is done and leaves one effect with its name.</summary>
    public Func<TestContextDb, IInboxStore, string, CancellationToken, Task<InboxResult>> Handle { get; set; } =
        async (db, _, name, ct) =>
        {
            db.Effects.Add(new Effect { Name = name });
            await db.SaveChangesAsync(ct);
            return InboxResult.Done;
        };

    /// <summary>Every line the registrations of this host logged.</summary>
    public ConcurrentQueue<string> Logs { get; } = new();

    public InboxTestHost(string connectionString)
    {
        var services = new ServiceCollection();
        // The processor's lines only: what Entity Framework logs about a failed command is not the inbox's.
        services.AddLogging(logging => logging.AddProvider(new CapturingLoggerProvider(Logs)));
        services.AddSingleton<TimeProvider>(Clock);
        services.AddDbContext<TestContextDb>((sp, options) => options.UseNpgsql(connectionString, npgsql => npgsql
            .ExecutionStrategy(dependencies => new PostgresRetryStrategy(dependencies,
                sp.GetRequiredService<ILogger<PostgresRetryStrategy>>(), maxRetryCount: 3, maxRetryDelay: TimeSpan.FromMilliseconds(100)))));
        services.AddInbox<TestContextDb>();
        services.AddScoped<IInboxHandler>(sp => new TestHandler(this, sp.GetRequiredService<TestContextDb>(), sp.GetRequiredService<IInboxStore>()));
        _provider = services.BuildServiceProvider(validateScopes: true);
    }

    public ValueTask DisposeAsync() => _provider.DisposeAsync();

    public static MessageEnvelope Envelope(string name, string orderingKey = "flight-1") =>
        new(Guid.NewGuid(), Type, 1, "AYT", new DateTimeOffset(2026, 12, 12, 9, 0, 0, TimeSpan.Zero), orderingKey,
            null, null, false, JsonSerializer.SerializeToElement(name));

    public async Task<bool> AcceptAsync(MessageEnvelope envelope, string source = Source)
    {
        await using var scope = _provider.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IInboxStore>().AcceptAsync(source, envelope, TestContext.Current.CancellationToken);
    }

    public async Task AcceptAsync(string name, string orderingKey = "flight-1") => Assert.True(await AcceptAsync(Envelope(name, orderingKey)));

    public Task<InboxRunResult> ProcessAsync() =>
        _provider.GetRequiredService<InboxProcessor>().ProcessAsync(ScopeAsync, TestContext.Current.CancellationToken);

    public Task<InboxStep> ProcessNextAsync() =>
        _provider.GetRequiredService<InboxProcessor>().ProcessNextAsync(ScopeAsync, TestContext.Current.CancellationToken);

    public async Task<T> QueryAsync<T>(Func<TestContextDb, IInboxStore, Task<T>> query)
    {
        await using var scope = _provider.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<TestContextDb>(), scope.ServiceProvider.GetRequiredService<IInboxStore>());
    }

    /// <summary>The names of the effects, in the order they were written.</summary>
    public Task<List<string>> EffectsAsync() =>
        QueryAsync((db, _) => db.Effects.OrderBy(e => e.Id).Select(e => e.Name).ToListAsync());

    public Task<List<InboxMessage>> RowsAsync() =>
        QueryAsync((db, _) => db.Inbox.AsNoTracking().OrderBy(m => m.Id).ToListAsync());

    private ValueTask<AsyncServiceScope> ScopeAsync(CancellationToken ct) => new(_provider.CreateAsyncScope());

    private sealed class TestHandler(InboxTestHost host, TestContextDb db, IInboxStore store) : IInboxHandler
    {
        public bool CanHandle(string type, int version) => type == Type && version == 1;

        public Task<InboxResult> HandleAsync(MessageEnvelope message, CancellationToken ct) =>
            host.Handle(db, store, message.Data.GetString()!, ct);
    }
}
