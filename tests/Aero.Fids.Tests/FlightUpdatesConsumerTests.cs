using Aero.Fids.Application;
using Aero.Fids.Application.FieldMappings;
using Aero.Fids.Application.Flights;
using Aero.Fids.Application.ReferenceData;
using Aero.Fids.Application.Statuses;
using Aero.Fids.Domain.Flights;
using Aero.Fids.Web.BackgroundServices;
using Aero.Fids.Web.Boards;
using Aero.Flight.Contracts.Topology;
using Aero.Shared.Domain;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using System.Text;
using System.Text.Json;

namespace Aero.Fids.Tests;

public class FlightUpdatesConsumerTests
{
    private const string _tenant = FakeFidsTenantStore.TenantId;
    private static readonly DateTimeOffset _now = new(2026, 12, 2, 8, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // Aero Flight publishes "{tenant}.{routing key}" (OutboxDispatchJob).
    [Theory(DisplayName = "A deleted flight leaves the board")]
    [InlineData(FlightTypes.Departure, RoutingKeys.Outbound.FlightDepartureCreated, RoutingKeys.Outbound.FlightDepartureDeleted)]
    [InlineData(FlightTypes.Arrival, RoutingKeys.Outbound.FlightArrivalCreated, RoutingKeys.Outbound.FlightArrivalDeleted)]
    public async Task Delete(string flightType, string createdKey, string deletedKey)
    {
        await using var services = new ServiceCollection().AddLogging().AddSignalR().Services.BuildServiceProvider();
        var hub = services.GetRequiredService<IHubContext<BoardHub>>();
        var zones = new TenantTimeZones();
        var store = new FlightBoardStore(new FakeClock(_now), zones);
        var mappings = new Mappings();
        var names = new NoNames();
        using var consumer = new FlightUpdatesConsumer(null!, store, mappings, mappings, names, hub, zones,
            new BoardPublisher(hub, store, mappings, names, NullLogger<BoardPublisher>.Instance), NullLogger<FlightUpdatesConsumer>.Instance);
        var body = Encoding.UTF8.GetBytes($$"""{"id":7,"type":"{{flightType}}","date":"2026-12-02","sta":"2026-12-02T10:00:00+00:00"}""");

        await consumer.ApplyAsync(Delivery($"{_tenant}.{createdKey}", body), Ct);
        Assert.Single(store.GetBoard(_tenant, flightType));

        await consumer.ApplyAsync(Delivery($"{_tenant}.{deletedKey}", body), Ct);
        Assert.Empty(store.GetBoard(_tenant, flightType));
    }

    private static BasicDeliverEventArgs Delivery(string routingKey, byte[] body)
    {
        var properties = new BasicProperties
        {
            Headers = new Dictionary<string, object?> { [MessageHeaders.Tenant] = Encoding.UTF8.GetBytes(_tenant) },
        };
        return new BasicDeliverEventArgs("consumer", 1, false, ExchangeNames.Flights, routingKey, properties, body, Ct);
    }

    private sealed class Mappings : IFieldMappingRegistry, IStatusMappingRegistry
    {
        private static readonly FlightFieldMapper _fields = FlightFieldMapper.Build(
        [
            FieldMapping.Create(FidsFlightFields.FlightId, null, "id"),
            FieldMapping.Create(FidsFlightFields.FlightType, null, "type"),
            FieldMapping.Create(FidsFlightFields.FlightDate, null, "date"),
            FieldMapping.Create(FidsFlightFields.ScheduledTime, null, "sta"),
        ]);

        Task<FlightFieldMapper> IFieldMappingRegistry.GetMapperAsync(string tenantId, CancellationToken ct) => Task.FromResult(_fields);
        Task<StatusMapper> IStatusMappingRegistry.GetMapperAsync(string tenantId, CancellationToken ct) => Task.FromResult(StatusMapper.Build([]));
        public void Invalidate(string tenantId) { }
    }

    private sealed class NoNames : IReferenceDataStore
    {
        public Task<bool> EnsureLoadedAsync(string tenantId, CancellationToken ct) => Task.FromResult(true);
        public Task<bool> ReloadAsync(string tenantId, CancellationToken ct) => Task.FromResult(true);
        public bool IsLoaded(string tenantId) => true;
        public IReadOnlyCollection<string> LoadedTenants => [];
        public TenantReferenceData Get(string tenantId) => TenantReferenceData.Empty;
        public bool Apply(string tenantId, string entity, string operation, string code, JsonElement? data) => false;
    }
}
