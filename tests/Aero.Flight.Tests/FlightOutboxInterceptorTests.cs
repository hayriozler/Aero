using Aero.Flight.Contracts.Topology;
using Aero.Flight.Domain.Messaging;
using Aero.Flight.Domain.Ops;
using Aero.Flight.Infrastructure.Persistence;
using Aero.Flight.Infrastructure.Persistence.Interceptors;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using System.Text.Json;

namespace Aero.Flight.Tests;

public class FlightOutboxInterceptorTests
{
    private static readonly DateTimeOffset _time = new(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);

    private sealed class CounterKeyAllocator(long start) : ISequenceKeyAllocator
    {
        private long _next = start;

        public Task AssignAsync(DbContext context, IReadOnlyCollection<EntityEntry> added, CancellationToken ct)
        {
            foreach (var entry in added)
            {
                var id = entry.Property("Id");
                id.CurrentValue = _next++;
                id.IsTemporary = false;
            }

            return Task.CompletedTask;
        }
    }

    private static AeroFlightDbContext CreateContext(string database, long firstKey = 1000)
    {
        var interceptor = new FlightOutboxInterceptor(new HttpContextAccessor(), TimeProvider.System, new CounterKeyAllocator(firstKey));
        var options = new DbContextOptionsBuilder<AeroFlightDbContext>()
            .UseInMemoryDatabase(database)
            .AddInterceptors(interceptor)
            .Options;
        return new AeroFlightDbContext(options);
    }

    private static List<OutboxMessage> Outbox(AeroFlightDbContext context) =>
        [.. context.OutboxMessageSet.AsNoTracking().OrderBy(m => m.Id)];

    [Fact]
    public async Task A_created_arrival_event_carries_the_assigned_flight_and_resource_ids()
    {
        await using var context = CreateContext(nameof(A_created_arrival_event_carries_the_assigned_flight_and_resource_ids));
        var flight = ArrivalFlight.Create("TK", "TK100", _time, "LHR");
        flight.AddGate("A1");
        context.Add(flight);

        await context.SaveChangesAsync();

        var message = Assert.Single(Outbox(context));
        Assert.Equal(RoutingKeys.Outbound.FlightArrivalCreated, message.RoutingKey);
        using var payload = JsonDocument.Parse(message.Payload);
        var root = payload.RootElement;
        Assert.Equal(flight.Id, root.GetProperty("flight").GetProperty("id").GetInt64());
        Assert.NotEqual(0, flight.Id);

        var routing = root.GetProperty("routingsResources")[0].GetProperty("resource");
        Assert.Equal(flight.Id, routing.GetProperty("flightId").GetInt64());
        Assert.Equal(flight.Routings.Single().Id, routing.GetProperty("id").GetInt64());

        var gate = root.GetProperty("gatesResources")[0].GetProperty("resource");
        Assert.Equal(flight.Id, gate.GetProperty("flightId").GetInt64());
        Assert.Equal(flight.OpsGates.Single().Id, gate.GetProperty("id").GetInt64());
    }

    [Fact]
    public async Task Several_new_flights_of_one_type_in_one_save_each_get_their_own_event()
    {
        await using var context = CreateContext(nameof(Several_new_flights_of_one_type_in_one_save_each_get_their_own_event));
        var first = DepartureFlight.Create("TK", "TK200", _time, "LHR");
        var second = DepartureFlight.Create("TK", "TK201", _time, "LHR");
        context.AddRange(first, second);

        await context.SaveChangesAsync();

        var messages = Outbox(context);
        Assert.Equal(2, messages.Count);
        Assert.All(messages, m => Assert.Equal(RoutingKeys.Outbound.FlightDepartureCreated, m.RoutingKey));
        var ids = messages.Select(m => JsonDocument.Parse(m.Payload).RootElement.GetProperty("flight").GetProperty("id").GetInt64()).ToList();
        Assert.Equal([first.Id, second.Id], ids.Order());
        Assert.Equal(2, ids.Distinct().Count());
    }

    [Fact]
    public async Task An_update_publishes_updated_with_the_same_flight_id()
    {
        var database = nameof(An_update_publishes_updated_with_the_same_flight_id);
        long id;
        await using (var seed = CreateContext(database))
        {
            var flight = ArrivalFlight.Create("TK", "TK300", _time, "LHR");
            seed.Add(flight);
            await seed.SaveChangesAsync();
            id = flight.Id;
        }

        await using var context = CreateContext(database, 5000);
        var loaded = await context.Set<ArrivalFlight>().Include(f => f.Routings).SingleAsync(f => f.Id == id);
        loaded.UpdateComment("changed");
        await context.SaveChangesAsync();

        var updated = Outbox(context).Single(m => m.RoutingKey == RoutingKeys.Outbound.FlightArrivalUpdated);
        Assert.Equal(id, JsonDocument.Parse(updated.Payload).RootElement.GetProperty("flight").GetProperty("id").GetInt64());
    }

    [Fact]
    public async Task Deleting_an_arrival_publishes_deleted_and_no_updated_event()
    {
        var database = nameof(Deleting_an_arrival_publishes_deleted_and_no_updated_event);
        long id;
        await using (var seed = CreateContext(database))
        {
            var flight = ArrivalFlight.Create("TK", "TK400", _time, "LHR");
            flight.AddGate("A1");
            seed.Add(flight);
            await seed.SaveChangesAsync();
            id = flight.Id;
        }

        await using var context = CreateContext(database, 5000);
        var loaded = await context.Set<ArrivalFlight>().Include(f => f.Routings).Include(f => f.OpsGates).SingleAsync(f => f.Id == id);
        var before = await context.OutboxMessageSet.CountAsync();
        context.Remove(loaded);
        await context.SaveChangesAsync();

        var deleted = Assert.Single(Outbox(context).Skip(before));
        Assert.Equal(RoutingKeys.Outbound.FlightArrivalDeleted, deleted.RoutingKey);
        using var payload = JsonDocument.Parse(deleted.Payload);
        Assert.Equal(RoutingKeys.Outbound.FlightArrivalDeleted, payload.RootElement.GetProperty("eventType").GetString());
        Assert.Equal("Arrival", payload.RootElement.GetProperty("flightType").GetString());
        Assert.Equal(id, payload.RootElement.GetProperty("flight").GetProperty("id").GetInt64());
        Assert.DoesNotContain(Outbox(context), m => m.RoutingKey == RoutingKeys.Outbound.FlightArrivalUpdated);
    }

    [Fact]
    public async Task Deleting_a_departure_publishes_a_departure_deleted_event()
    {
        var database = nameof(Deleting_a_departure_publishes_a_departure_deleted_event);
        long id;
        await using (var seed = CreateContext(database))
        {
            var flight = DepartureFlight.Create("TK", "TK500", _time, "LHR");
            seed.Add(flight);
            await seed.SaveChangesAsync();
            id = flight.Id;
        }

        await using var context = CreateContext(database, 5000);
        var loaded = await context.Set<DepartureFlight>().Include(f => f.Routings).SingleAsync(f => f.Id == id);
        context.Remove(loaded);
        await context.SaveChangesAsync();

        var deleted = Assert.Single(Outbox(context), m => m.RoutingKey == RoutingKeys.Outbound.FlightDepartureDeleted);
        using var payload = JsonDocument.Parse(deleted.Payload);
        Assert.Equal("Departure", payload.RootElement.GetProperty("flightType").GetString());
        Assert.Equal(id, payload.RootElement.GetProperty("flight").GetProperty("id").GetInt64());
        Assert.DoesNotContain(Outbox(context), m => m.RoutingKey == RoutingKeys.Outbound.FlightDepartureUpdated);
    }
}
