using Aero.Flight.Application.Interfaces;
using Aero.Flight.Contracts.Inbound;
using Aero.Flight.Contracts.Requests.Flights;
using Aero.Flight.Domain.Ops.Resources;
using Microsoft.EntityFrameworkCore;

namespace Aero.Flight.Application.OpsFlights.Resources;

// Single place every flight-resource source funnels through; Replace (full) and Patch (sparse) differ only in how they apply fields.
public interface IFlightResourceService<TResource> where TResource : ResourceBase
{
    Task<TResource> CreateAsync(long flightId, FlightResourceRequest request, CancellationToken ct);
    Task<TResource?> ReplaceAsync(long flightId, long resourceId, FlightResourceRequest request, CancellationToken ct);
    Task PatchAsync(TResource resource, FlightResourceOperation operation, CancellationToken ct);
    Task DeleteAsync(TResource resource, CancellationToken ct);

    // The same changes without saving, for applying several in one save.
    Task<TResource> StageCreateAsync(long flightId, FlightResourceRequest request, CancellationToken ct);
    void StagePatch(TResource resource, FlightResourceOperation operation);
    void StageDelete(TResource resource);
}

public sealed class FlightResourceService<TResource>(
    IFlightDbContext db, IFlightResourceFactory<TResource> factory, IResourceDefaultStatusResolver statusResolver)
    : IFlightResourceService<TResource>
    where TResource : ResourceBase
{
    public async Task<TResource> CreateAsync(long flightId, FlightResourceRequest request, CancellationToken ct)
    {
        var resource = await StageCreateAsync(flightId, request, ct);
        await db.SaveChangesAsync(ct);
        return resource;
    }

    public async Task<TResource> StageCreateAsync(long flightId, FlightResourceRequest request, CancellationToken ct)
    {
        var resource = factory.Create(flightId, request.Code);
        ApplyFull(resource, request);
        await statusResolver.EnsureDefaultStatusAsync(resource, ct);
        db.Add(resource);
        return resource;
    }

    public async Task<TResource?> ReplaceAsync(long flightId, long resourceId, FlightResourceRequest request, CancellationToken ct)
    {
        var resource = await db.Query<TResource>().FirstOrDefaultAsync(r => r.Id == resourceId && r.FlightId == flightId, ct);
        if (resource is null)
            return null;

        ApplyFull(resource, request);
        await db.SaveChangesAsync(ct);
        return resource;
    }

    public async Task PatchAsync(TResource resource, FlightResourceOperation operation, CancellationToken ct)
    {
        StagePatch(resource, operation);
        await db.SaveChangesAsync(ct);
    }

    public void StagePatch(TResource resource, FlightResourceOperation operation)
    {
        if (operation.Code is not null) resource.UpdateCode(operation.Code);
        if (operation.BeginPlan is not null || operation.EndPlan is not null) resource.SetPlan(operation.BeginPlan, operation.EndPlan);
        if (operation.BeginActual is not null || operation.EndActual is not null) resource.RecordActual(operation.BeginActual, operation.EndActual);
        if (operation.StatusCode is not null) resource.UpdateStatus(operation.StatusCode);
    }

    public async Task DeleteAsync(TResource resource, CancellationToken ct)
    {
        StageDelete(resource);
        await db.SaveChangesAsync(ct);
    }

    public void StageDelete(TResource resource) => db.Remove(resource);

    private static void ApplyFull(TResource resource, FlightResourceRequest r)
    {
        if (!string.Equals(resource.Code, r.Code, StringComparison.Ordinal))
            resource.UpdateCode(r.Code);
        resource.SetPlan(r.BeginPlan, r.EndPlan);
        resource.UpdateStatus(r.StatusCode);
        resource.RecordActual(r.BeginActual, r.EndActual);
        resource.UpdatePayer(r.PayerCompanyCode);
        resource.UpdateComplimentary(r.IsComplimentary);
        if (resource is OpsCounter counter)
            counter.UpdateCheckin(r.CheckinClassCode);
    }
}
