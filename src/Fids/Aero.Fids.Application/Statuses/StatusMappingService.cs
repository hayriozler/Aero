using Aero.Fids.Application.Persistence;
using Aero.Fids.Contracts.Responses;
using Aero.Fids.Domain;
using Aero.Fids.Domain.Flights;
using Aero.Shared.Application.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Aero.Fids.Application.Statuses;

public sealed class StatusMappingService(IFidsDbContext db, IStatusMappingRegistry registry, ITenantContext tenant) : IStatusMappingService
{
    public async Task<IReadOnlyList<StatusMappingResponse>> ListAsync(CancellationToken ct) =>
        [.. (await db.StatusMappingSet.AsNoTracking()
            .OrderBy(m => m.Dimension).ThenBy(m => m.FlightType).ThenBy(m => m.ExternalValue)
            .ToListAsync(ct))
            .Select(ToResponse)];

    public async Task<StatusMappingResponse> SetAsync(string dimension, string? flightType, string externalValue, string internalValue, CancellationToken ct)
    {
        if (!StatusMappingDimensions.All.Contains(dimension))
            throw new FidsValidationException($"Dimension must be one of: {string.Join(", ", StatusMappingDimensions.All)}.");

        if (dimension is not (StatusMappingDimensions.Flight or StatusMappingDimensions.Belt) && flightType is not null)
            throw new FidsValidationException("FlightType only applies to the Flight and Belt dimensions (arrival and departure belts).");

        if (flightType is not (null or "Arrival" or "Departure"))
            throw new FidsValidationException("FlightType must be 'Arrival', 'Departure', or omitted.");

        if (string.IsNullOrWhiteSpace(externalValue))
            throw new FidsValidationException("ExternalValue is required.");

        var validInternalValues = dimension == StatusMappingDimensions.Flight ? InternalFlightStatuses.All : InternalResourceStatuses.All;
        if (!validInternalValues.Contains(internalValue))
            throw new FidsValidationException($"InternalValue must be one of: {string.Join(", ", validInternalValues)}.");

        var existing = await db.StatusMappingSet.FirstOrDefaultAsync(
            m => m.Dimension == dimension && m.FlightType == flightType && m.ExternalValue == externalValue, ct);
        if (existing is null)
        {
            existing = StatusMapping.Create(dimension, flightType, externalValue, internalValue);
            db.StatusMappingSet.Add(existing);
        }
        else
        {
            existing.Update(internalValue);
        }

        await db.SaveChangesAsync(ct);
        registry.Invalidate(tenant.TenantId);

        return ToResponse(existing);
    }

    public async Task<bool> DeleteAsync(string dimension, string? flightType, string externalValue, CancellationToken ct)
    {
        var existing = await db.StatusMappingSet.FirstOrDefaultAsync(
            m => m.Dimension == dimension && m.FlightType == flightType && m.ExternalValue == externalValue, ct);
        if (existing is null)
            return false;

        db.StatusMappingSet.Remove(existing);
        await db.SaveChangesAsync(ct);
        registry.Invalidate(tenant.TenantId);

        return true;
    }

    private static StatusMappingResponse ToResponse(StatusMapping m) => new(m.Id, m.Dimension, m.FlightType, m.ExternalValue, m.InternalValue);
}
