using Aero.Shared.Contracts.Responses;

namespace Aero.Shared.Application.Tenancy;

// The time zones in the tenant catalog's Timezone table: the list a tenant's and an airport's time zone is chosen from.
public interface ITimezoneCatalog
{
    Task<IReadOnlyList<TimezoneResponse>> ListAsync(CancellationToken ct = default);
    Task<bool> ExistsAsync(string code, CancellationToken ct = default);
}
