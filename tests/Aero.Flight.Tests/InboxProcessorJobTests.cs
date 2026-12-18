using Aero.Flight.Application.Interfaces;
using Aero.Flight.Application.OpsFlights.InboundProcessors;
using Aero.Flight.Application.Scheduling;
using Aero.Flight.Contracts.Topology;
using Aero.Flight.Domain.Messaging;
using Aero.Flight.Infrastructure.Persistence;
using Aero.Shared.Contracts.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Testcontainers.PostgreSql;

namespace Aero.Flight.Tests;

/// <summary>One throw-away PostgreSQL container. Tests skip themselves without Docker.</summary>
public sealed class FlightInboxPostgresFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    private string? _unavailable;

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
            _unavailable = "PostgreSQL container could not be started (is Docker running?): " + ex.Message;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_container is not null)
            await _container.DisposeAsync();
    }

    public async Task<string> CreateDatabaseAsync()
    {
        Assert.SkipWhen(_unavailable is not null, _unavailable ?? string.Empty);
        var cs = new NpgsqlConnectionStringBuilder(_container!.GetConnectionString()) { Database = "t" + Guid.NewGuid().ToString("N") }.ConnectionString;
        await using var db = CreateContext(cs);
        await db.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
        return cs;
    }

    public static AeroFlightDbContext CreateContext(string connectionString) =>
        new(new DbContextOptionsBuilder<AeroFlightDbContext>().UseNpgsql(connectionString).Options);
}

/// <summary>One batch of the Flight inbox against PostgreSQL (Docker).</summary>
[Trait("Kind", "Postgres")]
public class InboxProcessorJobTests(FlightInboxPostgresFixture postgres) : IClassFixture<FlightInboxPostgresFixture>
{
    private static readonly DateTimeOffset _time = new(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task SeedAsync(string cs, params (string Type, string Payload)[] messages)
    {
        await using var db = FlightInboxPostgresFixture.CreateContext(cs);
        foreach (var (type, payload) in messages)
        {
            db.Add(InboxMessage.Create(type, type, payload, _time));
            await db.SaveChangesAsync(Ct); // one by one, so the ids follow this order
        }
    }

    // One run of the job, as Quartz does it: a new scope with its own context.
    private static async Task RunAsync(string cs, params Func<AeroFlightDbContext, IInboundMessageProcessor>[] processors)
    {
        var services = new ServiceCollection();
        services.AddScoped(_ => FlightInboxPostgresFixture.CreateContext(cs));
        services.AddScoped<IFlightDbContext>(sp => sp.GetRequiredService<AeroFlightDbContext>());
        foreach (var processor in processors)
            services.AddScoped(sp => processor(sp.GetRequiredService<AeroFlightDbContext>()));

        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var job = new InboxProcessorJob(provider.GetRequiredService<IServiceScopeFactory>(), null!, TimeProvider.System,
            NullLogger<InboxProcessorJob>.Instance);
        await job.ProcessTenantBatchAsync(scope.ServiceProvider, new TenantInfo("ZMA", "ZMA", "ZMA", true, []), Ct);
    }

    private static async Task<List<InboxMessage>> MessagesAsync(string cs)
    {
        await using var db = FlightInboxPostgresFixture.CreateContext(cs);
        return await db.InboxMessageSet.AsNoTracking().OrderBy(m => m.Id).ToListAsync(Ct);
    }

    private sealed class Processor(string type, Func<string, Task> process) : IInboundMessageProcessor
    {
        public string MessageType => type;
        public Task ProcessAsync(string payload, CancellationToken ct) => process(payload);
    }

    [Fact(DisplayName = "Messages nobody processes are marked failed and do not block the ones behind them")]
    public async Task Unknown_types_do_not_stall()
    {
        var cs = await postgres.CreateDatabaseAsync();
        await SeedAsync(cs, [.. Enumerable.Repeat((RoutingKeys.Inbound.MvtReceived, "{}"), 20), ("known", "{}")]);
        var handled = 0;
        Func<AeroFlightDbContext, IInboundMessageProcessor> known = _ => new Processor("known", _ => { handled++; return Task.CompletedTask; });

        await RunAsync(cs, known);
        await RunAsync(cs, known);

        Assert.Equal(1, handled);
        var messages = await MessagesAsync(cs);
        Assert.All(messages, m => Assert.NotNull(m.ProcessedAt));
        Assert.All(messages.Take(20), m => Assert.Equal((1, "No processor for this message type."), (m.Attempts, m.LastError)));
        Assert.Null(messages[20].LastError);
    }

    [Fact(DisplayName = "A transient database error leaves the message and those behind it for the next run")]
    public async Task Transient_errors_are_retried_in_order()
    {
        var cs = await postgres.CreateDatabaseAsync();
        await SeedAsync(cs, ("a", "1"), ("a", "2"), ("a", "3"));
        var seen = new List<string>();
        var fail = true;
        Func<AeroFlightDbContext, IInboundMessageProcessor> processor = db => new Processor("a", async payload =>
        {
            seen.Add(payload);
            if (payload == "2" && fail)
                // A serialization failure raised by the server, so it reaches the job the way a real one does.
                await db.Database.ExecuteSqlRawAsync("DO $$ BEGIN RAISE EXCEPTION USING ERRCODE = '40001'; END $$", Ct);
        });

        await RunAsync(cs, processor);

        var messages = await MessagesAsync(cs);
        Assert.Equal(["1", "2"], seen);
        Assert.Equal([true, false, false], messages.Select(m => m.ProcessedAt is not null));
        Assert.Equal(1, messages[1].Attempts);
        Assert.NotNull(messages[1].LastError);

        fail = false;
        await RunAsync(cs, processor);

        messages = await MessagesAsync(cs);
        Assert.Equal(["1", "2", "2", "3"], seen);
        Assert.All(messages, m => Assert.NotNull(m.ProcessedAt));
    }

    [Fact(DisplayName = "A message that cannot be read, or that breaks a constraint, is marked failed and the next one is processed")]
    public async Task Other_errors_fail_the_message()
    {
        var cs = await postgres.CreateDatabaseAsync();
        await SeedAsync(cs, (RoutingKeys.Inbound.ArrivalFlightCreated, "not json"), ("broken", "{}"), ("verbose", "{}"), ("known", "{}"));
        var handled = 0;

        await RunAsync(cs,
            db => new ArrivalFlightCreatedProcessor(db, null!, NullLogger<ArrivalFlightCreatedProcessor>.Instance),
            db => new Processor("broken", async _ => await db.Database.ExecuteSqlRawAsync(
                "DO $$ BEGIN RAISE EXCEPTION USING ERRCODE = '23505'; END $$", Ct)),
            _ => new Processor("verbose", _ => throw new InvalidOperationException(new string('x', 5000))),
            _ => new Processor("known", _ => { handled++; return Task.CompletedTask; }));

        Assert.Equal(1, handled);
        var messages = await MessagesAsync(cs);
        Assert.All(messages, m => Assert.NotNull(m.ProcessedAt));
        Assert.Equal([1, 1, 1, 0], messages.Select(m => m.Attempts));
    }
}
