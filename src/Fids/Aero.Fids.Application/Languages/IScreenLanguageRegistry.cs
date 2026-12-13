using Aero.Fids.Domain.Settings;

namespace Aero.Fids.Application.Languages;

/// <summary>Each tenant's languages and wording, cached for the screens until an admin changes them.</summary>
public interface IScreenLanguageRegistry
{
    Task<TenantScreenLanguages> GetAsync(string tenantId, CancellationToken ct);

    void Invalidate(string tenantId);
}
