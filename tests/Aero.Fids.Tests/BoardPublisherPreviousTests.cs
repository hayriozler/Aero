using Aero.Fids.Application.FieldMappings;
using Aero.Fids.Application.Flights;
using Aero.Fids.Application.ReferenceData;
using Aero.Fids.Domain.Flights;
using Aero.Fids.Web.Boards;
using Aero.Shared.Domain;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aero.Fids.Tests;

public class BoardPublisherPreviousTests
{
    [Fact]
    public async Task A_resource_screen_whose_flights_are_gone_gets_an_empty_snapshot()
    {
        var hub = new RecordingHub();
        var clock = new FakeClock(new DateTimeOffset(2026, 12, 2, 12, 0, 0, TimeSpan.Zero));
        var publisher = new BoardPublisher(
            hub, new FlightBoardStore(clock, new Application.TenantTimeZones()), new NoMappings(), new NoReference(),
            NullLogger<BoardPublisher>.Instance);
        var gone = Flights.Make(1, FlightTypes.Departure, resources: [new FidsResource(ResourceKinds.Gate, "A1", null, null)]);

        await publisher.PublishAllAsync("LTBA", TestContext.Current.CancellationToken, [gone]);

        var sent = Assert.Single(hub.Sent, s => s.Target == BoardGroups.NameForResource("LTBA", "Gate", "A1"));
        Assert.Equal("boardSnapshot", sent.Method);
        Assert.Empty(Assert.IsType<IReadOnlyList<object>>(sent.Payload, exactMatch: false));
    }

    private sealed class NoMappings : IFieldMappingRegistry
    {
        public Task<FlightFieldMapper> GetMapperAsync(string tenantId, CancellationToken ct) => Task.FromResult(FlightFieldMapper.Build([]));
        public void Invalidate(string tenantId) { }
    }

    private sealed class NoReference : IReferenceDataStore
    {
        public Task<bool> EnsureLoadedAsync(string tenantId, CancellationToken ct) => Task.FromResult(false);
        public Task<ReferenceLoadResult> ReloadAsync(string tenantId, CancellationToken ct) => Task.FromResult(new ReferenceLoadResult(false, null));
        public bool IsLoaded(string tenantId) => false;
        public IReadOnlyCollection<string> LoadedTenants => [];
        public TenantReferenceData Get(string tenantId) => TenantReferenceData.Empty;
        public bool Apply(string tenantId, string entity, string operation, string code, System.Text.Json.JsonElement? data) => false;
    }
}
