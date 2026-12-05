using Aero.Flight.Application.Interfaces;
using Aero.Flight.Application.OpsFlights.Resources;
using Aero.Flight.Contracts.Inbound;
using Aero.Flight.Contracts.Requests.Flights;
using Aero.Flight.Domain.Ops;
using Aero.Flight.Domain.Ops.Resources;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace Aero.Flight.Application.OpsFlights.InboundProcessors;

public abstract class FlightInboundProcessor<TMessage>(IFlightDbContext db) : IInboundMessageProcessor
{
    protected static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    protected IFlightDbContext Db => db;

    public abstract string MessageType { get; }

    public async Task ProcessAsync(string payload, CancellationToken ct)
    {
        var message = JsonSerializer.Deserialize<TMessage>(payload, JsonOptions);
        if (message is not null)
            await ApplyAsync(message, ct);
    }

    protected abstract Task ApplyAsync(TMessage message, CancellationToken ct);

    protected async Task<ArrivalFlight> FindArrivalAsync(long? id, string flightNumber, DateTimeOffset sta, CancellationToken ct)
    {
        if (id is { } flightId)
            return await Db.Query<ArrivalFlight>().FirstOrDefaultAsync(f => f.Id == flightId, ct)
                ?? throw new InvalidOperationException($"No arrival flight found for id {flightId}.");

        var flightDate = DateOnly.FromDateTime(sta.UtcDateTime.Date);
        return await Db.Query<ArrivalFlight>().FirstOrDefaultAsync(f => f.FlightNumber == flightNumber && f.FlightDate == flightDate, ct)
            ?? throw new InvalidOperationException($"No arrival flight found for '{flightNumber}' on {flightDate:O}.");
    }

    protected async Task<DepartureFlight> FindDepartureAsync(long? id, string flightNumber, DateTimeOffset std, CancellationToken ct)
    {
        if (id is { } flightId)
            return await Db.Query<DepartureFlight>().FirstOrDefaultAsync(f => f.Id == flightId, ct)
                ?? throw new InvalidOperationException($"No departure flight found for id {flightId}.");

        var flightDate = DateOnly.FromDateTime(std.UtcDateTime.Date);
        return await Db.Query<DepartureFlight>().FirstOrDefaultAsync(f => f.FlightNumber == flightNumber && f.FlightDate == flightDate, ct)
            ?? throw new InvalidOperationException($"No departure flight found for '{flightNumber}' on {flightDate:O}.");
    }

    protected async Task ApplyResourceMessageAsync<TResource>(
        IFlightResourceService<TResource> resourceService, long flightId, string resourceKind,
        IReadOnlyList<FlightResourceOperation> operations, CancellationToken ct)
        where TResource : ResourceBase
    {
        // One read and one save for the whole message, so the flight gets one outbox event, not one per operation.
        var resources = await Db.Query<TResource>().Where(r => r.FlightId == flightId).ToListAsync(ct);
        foreach (var op in operations)
        {
            switch (op.Operation)
            {
                case "assign":
                    resources.Add(await resourceService.StageCreateAsync(flightId, ToRequest(op), ct));
                    break;
                case "update":
                    resourceService.StagePatch(await FindResourceAsync(resources, flightId, resourceKind, op, ct), op);
                    break;
                case "release":
                    var released = await FindResourceAsync(resources, flightId, resourceKind, op, ct);
                    resources.Remove(released);
                    resourceService.StageDelete(released);
                    break;
                default:
                    throw new InvalidOperationException($"Unsupported resource operation '{op.Operation}'.");
            }
        }

        await Db.SaveChangesAsync(ct);
    }

    private static FlightResourceRequest ToRequest(FlightResourceOperation op) =>
        new(op.Code, op.BeginPlan, op.EndPlan, op.StatusCode, op.BeginActual, op.EndActual);

    // Found among the flight's resources, including ones assigned earlier in the same message.
    private async Task<TResource> FindResourceAsync<TResource>(
        List<TResource> resources, long flightId, string resourceKind, FlightResourceOperation op, CancellationToken ct)
        where TResource : ResourceBase
    {
        if (op.ResourceId is { } resourceId)
            return resources.FirstOrDefault(r => r.Id == resourceId)
                ?? await Db.Query<TResource>().FirstOrDefaultAsync(r => r.Id == resourceId, ct)
                ?? throw new InvalidOperationException($"No {resourceKind} resource found for id {resourceId}.");

        return resources.FirstOrDefault(r => string.Equals(r.Code, op.Code, StringComparison.Ordinal))
            ?? throw new InvalidOperationException($"No {resourceKind} resource found for flight {flightId} code '{op.Code}'.");
    }
}
