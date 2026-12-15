using System.Text.Json;

namespace Aero.Flight.Web.Services.Metadatas;

/// <summary>
/// Keeps each full lookup list for at most <see cref="MaxAge"/> per user session, so the keystrokes of
/// one search share a single fetch instead of downloading the whole table (28,000 aircraft) every time.
/// Any change made through this client drops the saved lists at once.
/// </summary>
public sealed class CachingMetadataClient(IMetadataClient inner, TimeProvider clock) : IMetadataClient
{
    public static readonly TimeSpan MaxAge = TimeSpan.FromSeconds(5);

    private readonly Dictionary<string, (DateTimeOffset Loaded, Task<IReadOnlyList<IReadOnlyDictionary<string, JsonElement>>> Rows)> _lists = [];
    private readonly Lock _gate = new();

    public Task<IReadOnlyList<IReadOnlyDictionary<string, JsonElement>>> GetAllAsync(string route, CancellationToken ct = default)
    {
        lock (_gate)
        {
            var now = clock.GetUtcNow();
            if (_lists.TryGetValue(route, out var saved) && now - saved.Loaded < MaxAge && !saved.Rows.IsFaulted && !saved.Rows.IsCanceled)
                return saved.Rows;

            // The shared fetch is not tied to one caller's token: another keystroke may be waiting for it.
            var rows = inner.GetAllAsync(route, CancellationToken.None);
            _lists[route] = (now, rows);
            return rows;
        }
    }

    public Task<MetadataPage> GetPageAsync(string route, int page, int pageSize, string? search, CancellationToken ct = default) =>
        inner.GetPageAsync(route, page, pageSize, search, ct);

    public async Task CreateAsync(string route, IReadOnlyDictionary<string, object?> body, CancellationToken ct = default)
    {
        await inner.CreateAsync(route, body, ct);
        Forget();
    }

    public async Task UpdateAsync(string route, string id, IReadOnlyDictionary<string, object?> body, CancellationToken ct = default)
    {
        await inner.UpdateAsync(route, id, body, ct);
        Forget();
    }

    public async Task<bool> DeleteAsync(string route, string id, CancellationToken ct = default)
    {
        var deleted = await inner.DeleteAsync(route, id, ct);
        Forget();
        return deleted;
    }

    public Task<IReadOnlyList<AuditEntryDto>> GetAuditAsync(string route, string id, CancellationToken ct = default) =>
        inner.GetAuditAsync(route, id, ct);

    private void Forget()
    {
        lock (_gate)
            _lists.Clear();
    }
}
