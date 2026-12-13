using Aero.Shared.Application.Tenancy;
using Aero.Shared.Contracts.Tenancy;
using Aero.Shared.Domain;
using Aero.TextMessageParser.Api.Tests.Infrastructure;
using Aero.TextMessageParser.Application.Persistence;
using Aero.TextMessageParser.Application.Publishing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using static Aero.TextMessageParser.Api.Tests.Infrastructure.MessagePipeline;
using static Aero.TextMessageParser.Api.Tests.Infrastructure.SampleMessages;

namespace Aero.TextMessageParser.Api.Tests.Publishing;

/// <summary>The event tables as the outbox of the broker: nothing is marked before the broker has it.</summary>
public class ParsedEventPublishingTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<string> DatabaseWithBagsAsync()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await using var db = PostgresFixture.CreateContext(cs);
        await SendAsync(db, BsmText(V, F, N1, P), T0);
        await SendAsync(db, BsmText(V, F, N2, P), T0.AddMinutes(1));
        await SendAsync(db, BsmText(V, F, N3, P), T0.AddMinutes(2));
        return cs;
    }

    private static async Task<int> UnpublishedAsync(string cs)
    {
        await using var db = PostgresFixture.CreateContext(cs);
        return await db.DepartureBaggageEvents.CountAsync(e => !e.IsConsumed, Ct);
    }

    [Fact(DisplayName = "Outbox: while the broker does not confirm nothing is marked; afterwards every event is published once, in order")]
    public async Task Events_stay_until_the_broker_confirms()
    {
        var cs = await DatabaseWithBagsAsync();
        var publisher = new CapturingPublisher { Refuse = _ => true };

        await using (var db = PostgresFixture.CreateContext(cs))
            await Assert.ThrowsAsync<IOException>(() => publisher.RunAsync(db));
        Check.Equal(3, await UnpublishedAsync(cs), "Nothing was confirmed.");

        // The broker goes away after the first message: the first is marked, the others are kept.
        var accepted = 0;
        publisher.Refuse = _ => accepted++ > 0;
        await using (var db = PostgresFixture.CreateContext(cs))
            await Assert.ThrowsAsync<IOException>(() => publisher.RunAsync(db));
        Check.Equal(2, await UnpublishedAsync(cs), "What the broker has is marked, also when the run fails.");

        publisher.Refuse = _ => false;
        await using (var db = PostgresFixture.CreateContext(cs))
            Check.Equal(2, await publisher.RunAsync(db), "The rest.");
        Check.SequenceEqual(["0220123456", "0220123457", "0220123458"], publisher.Departures.Select(d => d.BagTags[0]), "In id order, none twice.");
        Check.Equal(3, publisher.Messages.Select(m => m.MessageId).Distinct().Count(), "One id per event.");
        Check.True(publisher.Messages.All(m => m.TenantId == ApiFactory.TenantId), "The message names its tenant.");
    }

    [Fact(DisplayName = "Outbox: an event published again (crash before the mark) keeps its message id")]
    public async Task A_republished_event_has_the_same_id()
    {
        var cs = await DatabaseWithBagsAsync();
        var first = await CapturingPublisher.PublishAllAsync(cs);

        await using (var db = PostgresFixture.CreateContext(cs))
            await db.DepartureBaggageEvents.ExecuteUpdateAsync(s => s.SetProperty(e => e.IsConsumed, false), Ct);
        var again = await CapturingPublisher.PublishAllAsync(cs);

        Check.SequenceEqual(first.Messages.Select(m => m.MessageId), again.Messages.Select(m => m.MessageId), "The receiver recognises them.");
    }

    [Fact(DisplayName = "Upgrade: events the old pull feed had already consumed are not published, the others are")]
    public async Task Consumed_events_are_not_sent_again()
    {
        var cs = await DatabaseWithBagsAsync();
        await using (var db = PostgresFixture.CreateContext(cs))
        {
            var first = await db.DepartureBaggageEvents.MinAsync(e => e.Id, Ct);
            await db.DepartureBaggageEvents.Where(e => e.Id == first).ExecuteUpdateAsync(s => s.SetProperty(e => e.IsConsumed, true), Ct);
        }

        var published = await CapturingPublisher.PublishAllAsync(cs);

        Check.SequenceEqual(["0220123457", "0220123458"], published.Departures.Select(d => d.BagTags[0]), "Only what was never consumed.");
    }

    [Fact(DisplayName = "Dispatcher: a tenant whose database is down does not hold the others back")]
    public async Task One_tenant_failing_does_not_block_others()
    {
        var cs = await DatabaseWithBagsAsync();
        var publisher = new CapturingPublisher();
        var connections = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["down"] = "Host=127.0.0.1;Port=1;Database=down;Timeout=2",
            ["up"] = cs,
        };

        var services = new ServiceCollection().AddLogging();
        services.AddSingleton<ITenantStore>(new Tenants([Tenant("down"), Tenant("up")]));
        services.AddScoped<ITenantContext, TenantContext>();
        services.AddSingleton<IParsedEventPublisher>(publisher);
        services.AddScoped<ITextMessageParserDbContext>(sp => PostgresFixture.CreateContext(connections[sp.GetRequiredService<ITenantContext>().TenantId]));
        services.AddScoped<ParsedEventOutbox>();
        await using var provider = services.BuildServiceProvider();
        using var dispatcher = new ParsedEventDispatcher(provider.GetRequiredService<IServiceScopeFactory>(),
            provider.GetRequiredService<ITenantStore>(), publisher,
            Options.Create(new EventPublishingOptions { PollInterval = TimeSpan.FromMilliseconds(50) }),
            NullLogger<ParsedEventDispatcher>.Instance);

        await dispatcher.StartAsync(Ct);
        for (var i = 0; i < 200 && await UnpublishedAsync(cs) > 0; i++)
            await Task.Delay(50, Ct);
        await dispatcher.StopAsync(Ct);

        Check.Equal(0, await UnpublishedAsync(cs), "The healthy tenant is published.");
        Check.True(publisher.Messages.Count == 3 && publisher.Messages.All(m => m.TenantId == "up"), "Under its own tenant.");
    }

    [Fact(DisplayName = "Dispatcher: publishes only for tenants with a parser database and the Scanner interface")]
    public void Publishes_for_tenants_with_both_interfaces()
    {
        var parser = new TenantInterfaceInfo(TenantInterfaceSettingConst.TextParserInterfaceCodeKey,
            [new TenantInterfaceSettingInfo(TenantInterfaceSettingConst.TextParserConnectionStringKey, "cs")]);
        var scanner = new TenantInterfaceInfo(TenantInterfaceSettingConst.ScannerInterfaceCodeKey, []);

        Check.True(ParsedEventDispatcher.Publishes(new TenantInfo("t", "T", "IST", true, [parser, scanner])), "Both.");
        Check.True(!ParsedEventDispatcher.Publishes(new TenantInfo("t", "T", "IST", true, [parser])), "No Scanner: nobody would read the events.");
        Check.True(!ParsedEventDispatcher.Publishes(new TenantInfo("t", "T", "IST", true, [scanner])), "No parser database.");
    }

    private static TenantInfo Tenant(string id) => new(id, id, "IST", true,
        [
            new TenantInterfaceInfo(TenantInterfaceSettingConst.TextParserInterfaceCodeKey,
                [new TenantInterfaceSettingInfo(TenantInterfaceSettingConst.TextParserConnectionStringKey, "unused")]),
            new TenantInterfaceInfo(TenantInterfaceSettingConst.ScannerInterfaceCodeKey, []),
        ]);

    private sealed class Tenants(IReadOnlyList<TenantInfo> tenants) : ITenantStore
    {
        public Task<TenantInfo?> FindAsync(string tenantId, CancellationToken ct = default) =>
            Task.FromResult(tenants.FirstOrDefault(t => t.Id == tenantId));

        public Task<IReadOnlyList<TenantInfo>> GetActiveTenantsAsync(CancellationToken ct = default) => Task.FromResult(tenants);

        public void Invalidate() { }
    }
}
