using System.Text.Json;

namespace Aero.Flight.Web.Services.Metadatas;

public sealed record MetadataPage(IReadOnlyList<IReadOnlyDictionary<string, JsonElement>> Items, int TotalCount);

public sealed record AuditEntryDto(long Id, string Action, string ChangedBy, DateTime Timestamp, string Snapshot);

public interface IMetadataClient
{
    Task<IReadOnlyList<IReadOnlyDictionary<string, JsonElement>>> GetAllAsync(string route, CancellationToken ct = default);
    Task<MetadataPage> GetPageAsync(string route, int page, int pageSize, string? search, CancellationToken ct = default);
    Task CreateAsync(string route, IReadOnlyDictionary<string, object?> body, CancellationToken ct = default);
    Task UpdateAsync(string route, string id, IReadOnlyDictionary<string, object?> body, CancellationToken ct = default);
    Task<bool> DeleteAsync(string route, string id, CancellationToken ct = default);
    Task<IReadOnlyList<AuditEntryDto>> GetAuditAsync(string route, string id, CancellationToken ct = default);
}
