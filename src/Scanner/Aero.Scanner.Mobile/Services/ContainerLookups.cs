using Aero.Scanner.Contracts.Dtos;

namespace Aero.Scanner.Mobile.Services;

/// <summary>
/// The reference data the vehicle (ULD) screens need: container types, container classes (Local, Mixed, ...) and the
/// container statuses. Loaded from the server when the app starts and kept in memory; a failed load is retried the next
/// time a screen asks for it.
/// </summary>
public sealed class ContainerLookups(ApiClient api)
{
    private const string _statusPrefix = "CONTAINER_STATUS.";
    private readonly SemaphoreSlim _gate = new(1, 1);

    public bool IsLoaded { get; private set; }
    public IReadOnlyList<ContainerTypeDto> Types { get; private set; } = [];
    public IReadOnlyList<ContainerClassDto> Classes { get; private set; } = [];
    /// <summary>Status code and the text shown for it.</summary>
    public IReadOnlyList<(string Code, string Text)> Statuses { get; private set; } = [];

    /// <summary>Loads the lists once. Returns null on success, or the error message for the operator.</summary>
    public async Task<string?> EnsureLoadedAsync(CancellationToken ct = default)
    {
        if (IsLoaded) return null;
        await _gate.WaitAsync(ct);
        try
        {
            if (IsLoaded) return null;

            var types = await api.GetPlainAsync<List<ContainerTypeDto>>("api/container-types", ct);
            var classes = await api.GetPlainAsync<List<ContainerClassDto>>("api/container-classes", ct);
            var configs = await api.GetPlainAsync<List<SystemConfigurationDto>>("api/system-configs", ct);

            var error = !types.Success ? types.Error : !classes.Success ? classes.Error : !configs.Success ? configs.Error : null;
            if (error is not null) return error;

            Types = types.Data ?? [];
            Classes = classes.Data ?? [];
            Statuses = (configs.Data ?? [])
                .Where(c => c.Key.StartsWith(_statusPrefix, StringComparison.OrdinalIgnoreCase))
                .Select(c => (c.Value, c.Description ?? c.Value))
                .ToList();
            IsLoaded = true;
            return null;
        }
        finally
        {
            _gate.Release();
        }
    }
}
