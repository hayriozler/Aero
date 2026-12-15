using Aero.Flight.Application.OpsFlights.Queries;
using Aero.Flight.Domain.Ops;
using Aero.Flight.Infrastructure.Persistence;
using Aero.Flight.Infrastructure.Persistence.Interceptors;
using Aero.Shared.Infrastructure.Interceptors;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Aero.Flight.Tests;

public class ResourceAuditLabelTests
{
    private static readonly DateTimeOffset _time = new(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);

    private sealed class KeyAllocator : ISequenceKeyAllocator
    {
        private long _next = 3685;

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

    private static AeroFlightDbContext CreateContext(string database)
    {
        var accessor = new HttpContextAccessor();
        return new(new DbContextOptionsBuilder<AeroFlightDbContext>()
            .UseInMemoryDatabase(database)
            .AddInterceptors(
                new FlightOutboxInterceptor(accessor, TimeProvider.System, new KeyAllocator()),
                new AuditInterceptor(accessor, TimeProvider.System))
            .Options);
    }

    [Theory]
    [InlineData("103", "103")]
    [InlineData(null, "—")]
    public async Task Added_modified_and_deleted_counter_audits_name_the_counter_code_and_id(string? code, string shown)
    {
        await using var context = CreateContext($"{nameof(ResourceAuditLabelTests)}-{code}");
        var flight = DepartureFlight.Create("TK", "TK500", _time, "LHR", "D");
        var counter = flight.AddCounter(code);
        context.Add(flight);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        counter.SetPlan(_time.AddHours(-2), _time.AddHours(-1));
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        context.Remove(counter);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var entries = await new GetFlightFullAuditQueryHandler(context)
            .HandleAsync(new GetFlightFullAuditQuery(flight.Id, IsArrival: false), CancellationToken.None);

        var label = $"Counter {shown} (#{counter.Id})";
        var counterActions = entries.Select(e => e.Action).Where(a => a.StartsWith("Counter", StringComparison.Ordinal)).Order().ToList();
        Assert.Equal([$"{label}: Added", $"{label}: Deleted", $"{label}: Modified"], counterActions);

        foreach (var entry in entries.Where(e => e.Action.StartsWith("Counter", StringComparison.Ordinal)))
        {
            using var snapshot = System.Text.Json.JsonDocument.Parse(entry.Snapshot);
            Assert.Equal(counter.Id, snapshot.RootElement.GetProperty("Id").GetInt64());
            var storedCode = snapshot.RootElement.GetProperty("Code");
            Assert.Equal(code, storedCode.ValueKind == System.Text.Json.JsonValueKind.Null ? null : storedCode.GetString());
        }
    }

    [Fact]
    public async Task A_code_change_keeps_old_and_new_code_in_the_audit()
    {
        await using var context = CreateContext(nameof(A_code_change_keeps_old_and_new_code_in_the_audit));
        var flight = DepartureFlight.Create("TK", "TK501", _time, "LHR", "D");
        var counter = flight.AddCounter("101");
        context.Add(flight);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        counter.UpdateCode("103");
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var entries = await new GetFlightFullAuditQueryHandler(context)
            .HandleAsync(new GetFlightFullAuditQuery(flight.Id, IsArrival: false), CancellationToken.None);
        var modified = Assert.Single(entries, e => e.Action == $"Counter 103 (#{counter.Id}): Modified");

        using var snapshot = System.Text.Json.JsonDocument.Parse(modified.Snapshot);
        Assert.Equal(counter.Id, snapshot.RootElement.GetProperty("Id").GetInt64());
        var code = snapshot.RootElement.GetProperty("Code");
        Assert.Equal("101", code.GetProperty("old").GetString());
        Assert.Equal("103", code.GetProperty("new").GetString());
    }
}
