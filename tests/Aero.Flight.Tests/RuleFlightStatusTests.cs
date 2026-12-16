using Aero.Flight.Application.OpsFlights;
using Aero.Flight.Application.OpsFlights.Commands;
using Aero.Flight.Application.OpsFlights.Resources;
using Aero.Flight.Application.Rules;
using Aero.Flight.Contracts.Inbound;
using Aero.Flight.Contracts.Requests.Flights;
using Aero.Flight.Domain.Metadatas;
using Aero.Flight.Domain.Ops;
using Aero.Flight.Domain.Ops.Resources;
using Aero.Flight.Domain.Rules;
using Aero.Flight.Infrastructure.Persistence;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Contracts.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using static Aero.Flight.Tests.FlightServices;

namespace Aero.Flight.Tests;

public class RuleFlightStatusTests
{
    private static readonly DateTimeOffset _noon = new(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class Tenant : ITenantContext
    {
        public string TenantId => "t";
        public bool IsResolved => true;
        public string? GetSettingValue(string key) => null;
        public Task<string?> GetSettingValueAsync(string key, CancellationToken cancellationToken = default) => Task.FromResult<string?>(null);
        public void Set(TenantInfo tenant) => throw new NotSupportedException();
    }

    private sealed class NoStatuses : IResourceDefaultStatusResolver
    {
        public Task<string?> ResolveDefaultStatusCodeAsync<TResource>(CancellationToken ct) where TResource : ResourceBase => Task.FromResult<string?>(null);
        public Task<string?> ResolveCloseStatusCodeAsync<TResource>(CancellationToken ct) where TResource : ResourceBase => Task.FromResult<string?>(null);
        public Task<IResourceStatus?> FindByCodeAsync<TResource>(string code, CancellationToken ct) where TResource : ResourceBase => Task.FromResult<IResourceStatus?>(null);
        public Task EnsureDefaultStatusAsync<TResource>(TResource resource, CancellationToken ct) where TResource : ResourceBase => Task.CompletedTask;
    }

    // A new context for every change, as each request has: nothing of the flight is loaded beforehand.
    private static AeroFlightDbContext Open(string name) =>
        new(new DbContextOptionsBuilder<AeroFlightDbContext>().UseInMemoryDatabase(name).Options);

    private static RuleEngine Engine(AeroFlightDbContext context) => new(
        context, new FlightRuleFieldCatalog(), new GanttResourceColorTests.NoConfig(), new NoStatuses(),
        new MemoryCache(new MemoryCacheOptions()), new Tenant());

    private static async Task<long> DepartureWithRuleAsync(string name)
    {
        await using var context = await ContextAsync(name);
        var rule = Rule.Create("Diverted or in range", null, [RuleTrigger.DepartureUpdated], isEnabled: true, stopOnMatch: false);
        rule.AddConditionGroup(ConditionLogicalOperator.And).AddCondition("Status", ConditionOperator.In, "DIV,TMO");
        rule.AddAction(RuleActionType.RequireResourceCount, "RequiredCounters", "2", null, 0);
        rule.AddAction(RuleActionType.RequireResourceCount, "RequiredParkPositions", "1", null, 1);
        rule.AddAction(RuleActionType.AppendField, "Comment", "matched", null, 2);
        context.Add(rule);
        await context.SaveChangesAsync(Ct);

        var (_, departure) = await Creation(context).CreateDepartureAsync(new DepartureFlightCreationInput("TK", "101", _noon, "LHR"), Ct);
        return departure!.Id;
    }

    private static async Task SetStatusAsync(string name, long id, string status)
    {
        await using var context = Open(name);
        Assert.True(await new UpdateFlightStatusCommandHandler<DepartureFlight>(context, Engine(context), AutoClose)
            .HandleAsync(new UpdateFlightStatusCommand<DepartureFlight>(id, status), Ct));
    }

    private static async Task AssertStoredAsync(string name, int counters, int parkPositions, string? comment)
    {
        await using var context = Open(name);
        Assert.Equal(counters, await context.Set<OpsCounter>().CountAsync(Ct));
        Assert.Equal(parkPositions, await context.Set<OpsFlightParkPosition>().CountAsync(Ct));
        Assert.Equal(comment, (await context.Set<DepartureFlight>().SingleAsync(Ct)).Comment);
    }

    [Fact]
    public async Task A_status_change_runs_the_rule_only_for_the_chosen_statuses()
    {
        const string name = nameof(A_status_change_runs_the_rule_only_for_the_chosen_statuses);
        var id = await DepartureWithRuleAsync(name);

        await SetStatusAsync(name, id, "COM");
        await AssertStoredAsync(name, 0, 0, null);

        await SetStatusAsync(name, id, "DIV");
        await AssertStoredAsync(name, 2, 1, "matched");
    }

    [Fact]
    public async Task Later_status_changes_do_not_add_the_resources_again()
    {
        const string name = nameof(Later_status_changes_do_not_add_the_resources_again);
        var id = await DepartureWithRuleAsync(name);

        await SetStatusAsync(name, id, "DIV");
        await SetStatusAsync(name, id, "TMO");
        await SetStatusAsync(name, id, "DIV");

        await AssertStoredAsync(name, 2, 1, "matched");
    }

    [Fact]
    public async Task A_full_edit_and_an_inbound_message_run_the_same_rule()
    {
        const string name = nameof(A_full_edit_and_an_inbound_message_run_the_same_rule);
        var id = await DepartureWithRuleAsync(name);

        await using (var context = Open(name))
        {
            var service = new FlightUpdateService(context, Engine(context), new FlightCountryTypeResolver(context), new FlightAutoLinker(context), AutoClose);
            await service.ReplaceDepartureAsync(id, new UpdateDepartureFlightRequest(_noon, "LHR", "J", "101", "DIV"), Ct);
        }

        await AssertStoredAsync(name, 2, 1, "matched");

        await using (var context = Open(name))
        {
            var service = new FlightUpdateService(context, Engine(context), new FlightCountryTypeResolver(context), new FlightAutoLinker(context), AutoClose);
            var flight = await context.Set<DepartureFlight>().SingleAsync(Ct);
            await service.PatchDepartureAsync(flight, new DepartureFlightUpdated("101", _noon, id, FlightStatusCode: "TMO"), Ct);
        }

        await AssertStoredAsync(name, 2, 1, "matched");
    }

    [Fact]
    public async Task The_rule_editor_gets_every_flight_status_for_the_status_field_only()
    {
        await using var context = Open(nameof(The_rule_editor_gets_every_flight_status_for_the_status_field_only));
        var codes = Enumerable.Range(10, 60).Select(i => $"S{i}").ToList();
        foreach (var code in codes)
        {
            var status = (FlightStatus)Activator.CreateInstance(typeof(FlightStatus), nonPublic: true)!;
            context.Entry(status).Property(s => s.Code).CurrentValue = code;
            context.Entry(status).Property(s => s.Name).CurrentValue = code;
            context.Add(status);
        }

        foreach (var key in new[] { FlightRuleFieldCatalog.StatusKey, "AirlineCode" })
        {
            var field = (RuleFieldMetadata)Activator.CreateInstance(typeof(RuleFieldMetadata), nonPublic: true)!;
            context.Entry(field).Property(f => f.Key).CurrentValue = key;
            context.Entry(field).Property(f => f.Label).CurrentValue = key;
            context.Entry(field).Property(f => f.DataType).CurrentValue = "String";
            context.Add(field);
        }

        await context.SaveChangesAsync(Ct);

        var metadata = await new RuleMetadataQueryHandler(context).HandleAsync(new GetRuleMetadataQuery(), Ct);

        Assert.Equal(codes, metadata.Fields.Single(f => f.Key == FlightRuleFieldCatalog.StatusKey).EnumValues!.Select(v => v.Value));
        Assert.Null(metadata.Fields.Single(f => f.Key == "AirlineCode").EnumValues);
    }
}
