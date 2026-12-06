using Aero.Flight.Contracts.Topology;
using Aero.Flight.Domain.Ops;
using Aero.Flight.Infrastructure.Persistence;
using Aero.Flight.Infrastructure.Persistence.Interceptors;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace Aero.Flight.Tests;

public sealed class PostgresFactAttribute : FactAttribute
{
    public const string Variable = "AERO_TEST_POSTGRES";

    public PostgresFactAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(Variable)))
            Skip = $"Set {Variable} to a PostgreSQL connection string (a throwaway server) to run this test.";
    }
}

public class FlightOutboxPostgresTests
{
    private static readonly DateTimeOffset _time = new(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);

    private static AeroFlightDbContext CreateContext(string database)
    {
        // Replica mode skips the metadata foreign keys, which this test does not seed.
        var connection = $"{Environment.GetEnvironmentVariable(PostgresFactAttribute.Variable)};Database={database};Options=-c session_replication_role=replica";
        var interceptor = new FlightOutboxInterceptor(new HttpContextAccessor(), TimeProvider.System, new SequenceKeyAllocator());
        var options = new DbContextOptionsBuilder<AeroFlightDbContext>()
            .UseNpgsql(connection)
            .AddInterceptors(interceptor)
            .Options;
        return new AeroFlightDbContext(options);
    }

    [PostgresFact]
    public async Task Created_and_deleted_events_carry_the_real_database_ids()
    {
        var database = $"flight_outbox_{Guid.NewGuid():N}";
        await using var context = CreateContext(database);
        await context.Database.EnsureCreatedAsync();
        try
        {
            var first = ArrivalFlight.Create("TK", "TK100", _time, "LHR");
            first.AddGate("A1");
            var second = ArrivalFlight.Create("TK", "TK101", _time, "LHR");
            context.AddRange(first, second);
            await context.SaveChangesAsync();

            Assert.True(first.Id > 0 && second.Id > 0 && first.Id != second.Id);
            var created = context.OutboxMessageSet.AsNoTracking().Where(m => m.RoutingKey == RoutingKeys.Outbound.FlightArrivalCreated).ToList();
            Assert.Equal(2, created.Count);

            var byId = created.ToDictionary(m => JsonDocument.Parse(m.Payload).RootElement.GetProperty("flight").GetProperty("id").GetInt64());
            Assert.Equal([first.Id, second.Id], byId.Keys.Order());

            using var firstPayload = JsonDocument.Parse(byId[first.Id].Payload);
            var gate = firstPayload.RootElement.GetProperty("gatesResources")[0].GetProperty("resource");
            Assert.Equal(first.Id, gate.GetProperty("flightId").GetInt64());
            Assert.Equal(first.OpsGates.Single().Id, gate.GetProperty("id").GetInt64());
            Assert.Equal(first.Routings.Single().Id, firstPayload.RootElement.GetProperty("routingsResources")[0].GetProperty("resource").GetProperty("id").GetInt64());

            var stored = await context.Set<ArrivalFlight>().AsNoTracking().Select(f => f.Id).ToListAsync();
            Assert.Equal([first.Id, second.Id], stored.Order());

            context.ChangeTracker.Clear();
            var loaded = await context.Set<ArrivalFlight>().Include(f => f.Routings).Include(f => f.OpsGates).SingleAsync(f => f.Id == first.Id);
            context.Remove(loaded);
            await context.SaveChangesAsync();

            var deleted = Assert.Single(context.OutboxMessageSet.AsNoTracking().Where(m => m.RoutingKey == RoutingKeys.Outbound.FlightArrivalDeleted).ToList());
            Assert.Equal(first.Id, JsonDocument.Parse(deleted.Payload).RootElement.GetProperty("flight").GetProperty("id").GetInt64());
            Assert.DoesNotContain(context.OutboxMessageSet.AsNoTracking().ToList(), m => m.RoutingKey == RoutingKeys.Outbound.FlightArrivalUpdated);
        }
        finally
        {
            await context.Database.EnsureDeletedAsync();
        }
    }
}
