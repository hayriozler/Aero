using Aero.Fids.Application.Persistence;
using Aero.Fids.Application.ScreenDesigns;
using Aero.Fids.Contracts.Requests;
using Aero.Fids.Contracts.Responses;
using Aero.Fids.Domain;
using Aero.Fids.Domain.Boards;
using Aero.Fids.Domain.Settings;
using Aero.Shared.Application.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Aero.Fids.Application.DisplayClients;

public sealed class DisplayClientService(
    IFidsDbContext db, IDisplayClientRegistry registry, ITenantContext tenant, IScreenDesignNotifier screenDesigns) : IDisplayClientService
{
    public async Task<IReadOnlyList<DisplayClientResponse>> ListAsync(CancellationToken ct) =>
        [.. (await db.DisplayClientSet.AsNoTracking().OrderBy(d => d.Name).ToListAsync(ct)).Select(ToResponse)];

    public async Task<DisplayClientResponse> CreateAsync(DisplayClientRequest request, CancellationToken ct)
    {
        await ValidateAsync(request, null, ct);

        var created = DisplayClient.Create(
            request.Name, request.Type, request.ResourceCode, request.Location, request.ScreenCount, DateTimeOffset.UtcNow);
        created.UseScreenDesign(request.ScreenDesignId, DateTimeOffset.UtcNow);
        created.UseLanguage(ScreenLanguage.NormalizeCode(request.Language), DateTimeOffset.UtcNow);
        db.DisplayClientSet.Add(created);
        await db.SaveChangesAsync(ct);
        registry.Invalidate(tenant.TenantId);

        return ToResponse(created);
    }

    public async Task<DisplayClientResponse?> UpdateAsync(long id, DisplayClientRequest request, CancellationToken ct)
    {
        await ValidateAsync(request, id, ct);

        var existing = await db.DisplayClientSet.FirstOrDefaultAsync(d => d.Id == id, ct);
        if (existing is null)
            return null;

        var designMayChange = existing.ScreenDesignId != request.ScreenDesignId || existing.Type != request.Type;
        existing.Update(
            request.Name, request.Type, request.ResourceCode, request.Location, request.ScreenCount,
            request.IsActive, DateTimeOffset.UtcNow);
        existing.UseScreenDesign(request.ScreenDesignId, DateTimeOffset.UtcNow);
        existing.UseLanguage(ScreenLanguage.NormalizeCode(request.Language), DateTimeOffset.UtcNow);
        await db.SaveChangesAsync(ct);
        registry.Invalidate(tenant.TenantId);
        // Its screens look up their design again and reload if it is another one.
        if (designMayChange)
            await screenDesigns.DesignsChangedAsync(tenant.TenantId, ct);

        return ToResponse(existing);
    }

    public async Task<bool> DeleteAsync(long id, CancellationToken ct)
    {
        var existing = await db.DisplayClientSet.FirstOrDefaultAsync(d => d.Id == id, ct);
        if (existing is null)
            return false;

        db.DisplayClientSet.Remove(existing);
        await db.SaveChangesAsync(ct);
        registry.Invalidate(tenant.TenantId);

        return true;
    }

    private async Task ValidateAsync(DisplayClientRequest request, long? excludingId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            throw new FidsValidationException("Name is required.");

        if (!DisplayClientTypes.All.Contains(request.Type))
            throw new FidsValidationException($"Type must be one of: {string.Join(", ", DisplayClientTypes.All)}.");

        if (request.ScreenCount is < 1 or > _maxScreens)
            throw new FidsValidationException($"Number of screens must be between 1 and {_maxScreens}.");

        if (request.ScreenCount > 1 && DisplayClientTypes.ResourceTypes.Contains(request.Type, StringComparer.OrdinalIgnoreCase))
            throw new FidsValidationException("Only flight lists can be a bank of several screens.");

        if (!string.IsNullOrWhiteSpace(request.Language))
        {
            var code = ScreenLanguage.NormalizeCode(request.Language);
            if (code is null || !await db.ScreenLanguageSet.AnyAsync(l => l.Code == code, ct))
            {
                var codes = await db.ScreenLanguageSet.Select(l => l.Code).OrderBy(c => c).ToListAsync(ct);
                throw new FidsValidationException($"Language must be one of: {string.Join(", ", codes)}, or empty for the default.");
            }
        }

        if (await db.DisplayClientSet.AnyAsync(d => d.Name == request.Name && d.Id != excludingId, ct))
            throw new FidsValidationException($"A display client named '{request.Name}' already exists.");

        if (request.ScreenDesignId is { } designId)
        {
            var design = await db.ScreenDesignSet.AsNoTracking().FirstOrDefaultAsync(d => d.Id == designId, ct)
                ?? throw new FidsValidationException($"Screen design {designId} was not found.");
            if (!string.Equals(design.ScreenType, request.Type, StringComparison.OrdinalIgnoreCase))
                throw new FidsValidationException($"'{design.Name}' is a design for {design.ScreenType} screens, not {request.Type}.");
        }
    }

    private const int _maxScreens = 20;

    private static DisplayClientResponse ToResponse(DisplayClient d) =>
        new(d.Id, d.Name, d.Type, d.ResourceCode, d.Location, d.ScreenCount, d.IsActive, d.ScreenDesignId, d.Language);
}
