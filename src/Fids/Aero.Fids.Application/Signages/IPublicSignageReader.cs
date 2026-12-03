using Aero.Fids.Domain.Signages;

namespace Aero.Fids.Application.Signages;

public interface IPublicSignageReader
{
    Task<IReadOnlyList<ActiveSignageItem>> GetActiveAsync(string tenantId, CancellationToken ct);
    Task<(byte[] Data, string ContentType)?> GetImageAsync(string tenantId, long id, CancellationToken ct);
}
