using Aero.Fids.Domain.Signages;

namespace Aero.Fids.Application.Signages;

public interface IPublicSignageReader
{
    Task<IReadOnlyList<ActiveSignageItem>> GetActiveAsync(CancellationToken ct);
    Task<(byte[] Data, string ContentType)?> GetImageAsync(long id, CancellationToken ct);
}