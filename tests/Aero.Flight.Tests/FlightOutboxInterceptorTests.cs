using Aero.Flight.Contracts.Topology;
using Aero.Flight.Domain.Messaging;
using Aero.Flight.Domain.Ops;
using Aero.Flight.Domain.Ops.Resources;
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

        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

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

        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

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
            await seed.SaveChangesAsync(TestContext.Current.CancellationToken);
            id = flight.Id;
        }

        await using var context = CreateContext(database, 5000);
        var loaded = await context.Set<ArrivalFlight>().Include(f => f.Routings).SingleAsync(f => f.Id == id, TestContext.Current.CancellationToken);
        loaded.UpdateComment("changed");
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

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
            await seed.SaveChangesAsync(TestContext.Current.CancellationToken);
            id = flight.Id;
        }

        await using var context = CreateContext(database, 5000);
        var loaded = await context.Set<ArrivalFlight>().Include(f => f.Routings).Include(f => f.OpsGates).SingleAsync(f => f.Id == id, TestContext.Current.CancellationToken);
        var before = await context.OutboxMessageSet.CountAsync(TestContext.Current.CancellationToken);
        context.Remove(loaded);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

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
            await seed.SaveChangesAsync(TestContext.Current.CancellationToken);
            id = flight.Id;
        }

        await using var context = CreateContext(database, 5000);
        var loaded = await context.Set<DepartureFlight>().Include(f => f.Routings).SingleAsync(f => f.Id == id, TestContext.Current.CancellationToken);
        context.Remove(loaded);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var deleted = Assert.Single(Outbox(context), m => m.RoutingKey == RoutingKeys.Outbound.FlightDepartureDeleted);
        using var payload = JsonDocument.Parse(deleted.Payload);
        Assert.Equal("Departure", payload.RootElement.GetProperty("flightType").GetString());
        Assert.Equal(id, payload.RootElement.GetProperty("flight").GetProperty("id").GetInt64());
        Assert.DoesNotContain(Outbox(context), m => m.RoutingKey == RoutingKeys.Outbound.FlightDepartureUpdated);
    }

    [Fact]
    public async Task Moving_a_counter_sends_old_and_new_times_and_the_next_move_starts_from_the_saved_state()
    {
        var database = nameof(Moving_a_counter_sends_old_and_new_times_and_the_next_move_starts_from_the_saved_state);
        var begin = _time.AddHours(-3);
        long flightId;
        await using (var seed = CreateContext(database))
        {
            var flight = DepartureFlight.Create("TK", "TK400", _time, "LHR");
            flight.AddCounter("C10").SetPlan(begin, begin.AddHours(2));
            seed.Add(flight);
            await seed.SaveChangesAsync(TestContext.Current.CancellationToken);
            flightId = flight.Id;
        }

        await using var context = CreateContext(database, 5000);
        var counter = await context.Set<OpsCounter>().SingleAsync(c => c.FlightId == flightId, TestContext.Current.CancellationToken);

        counter.SetPlan(begin.AddMinutes(30), begin.AddHours(2).AddMinutes(30));
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        counter.SetPlan(begin.AddMinutes(45), begin.AddHours(2).AddMinutes(45));
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var updates = Outbox(context).Where(m => m.RoutingKey == RoutingKeys.Outbound.FlightDepartureUpdated).ToList();
        Assert.Equal(2, updates.Count);
        AssertMove(updates[0], begin, begin.AddMinutes(30));
        AssertMove(updates[1], begin.AddMinutes(30), begin.AddMinutes(45));

        static void AssertMove(OutboxMessage message, DateTimeOffset oldBegin, DateTimeOffset newBegin)
        {
            using var payload = JsonDocument.Parse(message.Payload);
            var root = payload.RootElement;

            var row = root.GetProperty("countersResources")[0];
            Assert.Equal("updated", row.GetProperty("operation").GetString());
            Assert.Equal("C10", row.GetProperty("resource").GetProperty("code").GetString());
            Assert.False(row.GetProperty("resource").TryGetProperty("lastCode", out _));
            var rowChanges = row.GetProperty("changes");
            Assert.Equal(oldBegin, rowChanges.GetProperty("beginPlan").GetProperty("old").GetDateTimeOffset());
            Assert.Equal(newBegin, rowChanges.GetProperty("beginPlan").GetProperty("new").GetDateTimeOffset());
            Assert.False(rowChanges.TryGetProperty("code", out _));

            var flightBegin = root.GetProperty("changes").GetProperty("counterBegin");
            Assert.Equal(oldBegin, flightBegin.GetProperty("old").GetDateTimeOffset());
            Assert.Equal(newBegin, flightBegin.GetProperty("new").GetDateTimeOffset());
            Assert.Equal(newBegin, root.GetProperty("flight").GetProperty("counterBegin").GetDateTimeOffset());
        }
    }

    [Fact]
    public async Task Resource_changes_on_several_flights_in_one_save_each_carry_that_flights_own_resources()
    {
        var database = nameof(Resource_changes_on_several_flights_in_one_save_each_carry_that_flights_own_resources);
        long firstId, secondId;
        await using (var seed = CreateContext(database))
        {
            var first = ArrivalFlight.Create("TK", "TK500", _time, "LHR");
            first.AddGate("A1");
            first.AddGate("A2");
            var second = ArrivalFlight.Create("TK", "TK501", _time, "LHR");
            second.AddGate("B1");
            seed.AddRange(first, second);
            await seed.SaveChangesAsync(TestContext.Current.CancellationToken);
            (firstId, secondId) = (first.Id, second.Id);
        }

        // Only gate rows are loaded, so the flights' snapshots and their other gates come from the database.
        await using var context = CreateContext(database, 5000);
        var before = await context.OutboxMessageSet.CountAsync(TestContext.Current.CancellationToken);
        foreach (var gate in await context.Set<OpsArrivalGate>().Where(g => g.Code == "A1" || g.Code == "B1").ToListAsync(TestContext.Current.CancellationToken))
            gate.UpdateStatus("OPN");
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var events = Outbox(context).Skip(before)
            .Select(m => JsonDocument.Parse(m.Payload).RootElement)
            .ToDictionary(e => e.GetProperty("flight").GetProperty("id").GetInt64());
        Assert.Equal([firstId, secondId], events.Keys.Order());
        Assert.Equal(["A1", "A2"], GateCodes(events[firstId]));
        Assert.Equal(["B1"], GateCodes(events[secondId]));

        static List<string?> GateCodes(JsonElement root) =>
            [.. root.GetProperty("gatesResources").EnumerateArray().Select(r => r.GetProperty("resource").GetProperty("code").GetString()).Order()];
    }
}
