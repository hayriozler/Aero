using Aero.Flight.Application.OpsFlights.Queries;
using Aero.Flight.Domain.Ops;
using Aero.Flight.Domain.Ops.Resources;
using Aero.Flight.Infrastructure.Persistence;
using Aero.Flight.Infrastructure.Persistence.Interceptors;
using Aero.Shared.Application.Managers;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Contracts.Tenancy;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using System.Text.Json;

namespace Aero.Flight.Tests;

// What FIDS needs to show code shares: every flight event and the movements list carry all of them.
public class CodeShareFeedTests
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

    private static AeroFlightDbContext CreateContext(string database, long firstKey = 1000) => new(
        new DbContextOptionsBuilder<AeroFlightDbContext>()
            .UseInMemoryDatabase(database)
            .AddInterceptors(new FlightOutboxInterceptor(new HttpContextAccessor(), TimeProvider.System, new CounterKeyAllocator(firstKey)))
            .Options);

    private static List<string> LastCodeShares(AeroFlightDbContext context)
    {
        var message = context.OutboxMessageSet.AsNoTracking().OrderBy(m => m.Id).ToList().Last();
        using var payload = JsonDocument.Parse(message.Payload);
        return [.. payload.RootElement.GetProperty("flight").GetProperty("codeShares").EnumerateArray()
            .Select(c => c.GetProperty("airlineCode").GetString() + " " + c.GetProperty("flightNumber").GetString())];
    }

    [Fact]
    public async Task Departure_events_carry_the_code_shares_on_creation_and_on_every_later_change()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var context = CreateContext(nameof(Departure_events_carry_the_code_shares_on_creation_and_on_every_later_change));
        var flight = DepartureFlight.Create("TK", "100", _time, "LHR", "D");
        flight.AddCodeShare("LH", "900");
        context.Add(flight);
        await context.SaveChangesAsync(ct);
        Assert.Equal(["LH 900"], LastCodeShares(context));

        flight.UpdateComment("changed");
        await context.SaveChangesAsync(ct);
        Assert.Equal(["LH 900"], LastCodeShares(context));
    }

    [Fact]
    public async Task Adding_changing_and_removing_a_code_share_each_publish_the_flight()
    {
        var ct = TestContext.Current.CancellationToken;
        var database = nameof(Adding_changing_and_removing_a_code_share_each_publish_the_flight);
        long id;
        await using (var seed = CreateContext(database))
        {
            var flight = ArrivalFlight.Create("TK", "101", _time, "LHR", "D");
            seed.Add(flight);
            await seed.SaveChangesAsync(ct);
            id = flight.Id;
        }

        await using var context = CreateContext(database, 5000);
        var share = OpsArrivalCodeShare.Create(id, "LH", "901");
        context.Add(share);
        await context.SaveChangesAsync(ct);
        Assert.Equal(["LH 901"], LastCodeShares(context));

        var second = OpsArrivalCodeShare.Create(id, "BA", "77");
        context.Add(second);
        await context.SaveChangesAsync(ct);
        Assert.Equal(["LH 901", "BA 77"], LastCodeShares(context));

        share.UpdateDesignator("LH", "902");
        await context.SaveChangesAsync(ct);
        Assert.Equal(["LH 902", "BA 77"], LastCodeShares(context).Order(StringComparer.Ordinal).Reverse());

        context.Remove(share);
        await context.SaveChangesAsync(ct);
        Assert.Equal(["BA 77"], LastCodeShares(context));
    }

    private sealed class Config : IAeroConfigManager
    {
        public Task<string?> GetAsync(string configurationName, CancellationToken ct) => Task.FromResult<string?>(null);
        public Task<int> GetIntAsync(string configurationName, int fallback, CancellationToken ct) => Task.FromResult(fallback);
        public Task<IReadOnlyDictionary<string, string>> GetByPrefixAsync(string prefix, CancellationToken ct) =>
            Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string>());
        public Task SetAsync(string configurationName, string value, CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class Tenant : ITenantContext
    {
        public string TenantId => "t";
        public bool IsResolved => true;
        public string? GetSettingValue(string key) => "ZMA";
        public Task<string?> GetSettingValueAsync(string key, CancellationToken cancellationToken = default) => Task.FromResult<string?>("ZMA");
        public void Set(TenantInfo tenant) => throw new NotSupportedException();
    }

    [Fact]
    public async Task The_movements_list_gives_each_side_its_own_code_shares()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var context = CreateContext(nameof(The_movements_list_gives_each_side_its_own_code_shares));
        var departure = DepartureFlight.Create("TK", "200", _time, "LHR", "D");
        departure.AddCodeShare("LH", "910");
        departure.AddCodeShare("BA", "911");
        context.AddRange(departure, ArrivalFlight.Create("TK", "201", _time, "LHR", "D"));
        await context.SaveChangesAsync(ct);

        var day = DateOnly.FromDateTime(_time.UtcDateTime);
        var result = await new GetFlightsQueryHandler(context, new Tenant(), new Config(), TimeProvider.System)
            .HandleAsync(new GetFlightsQuery(day, day, null, null, null, null, null, null, null, 1, null), ct);

        var departureRow = result.Items.Single(r => r.DepartureId == departure.Id);
        Assert.Equal([new FlightCodeShare("LH", "910"), new FlightCodeShare("BA", "911")], departureRow.DepartureCodeShares);
        Assert.Null(departureRow.ArrivalCodeShares);
        Assert.Empty(result.Items.Single(r => r.ArrivalId is not null).ArrivalCodeShares!);
    }
}
