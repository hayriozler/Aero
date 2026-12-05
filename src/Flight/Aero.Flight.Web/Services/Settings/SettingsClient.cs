using Aero.Flight.Contracts.Settings;

namespace Aero.Flight.Web.Services.Settings;

public interface ISettingsClient
{
    Task<IReadOnlyList<SettingResponse>> GetAllAsync(CancellationToken ct = default);
    Task<SettingResponse> CreateAsync(SettingRequest request, CancellationToken ct = default);
    Task<SettingResponse> UpdateAsync(string name, SettingRequest request, CancellationToken ct = default);
    Task<bool> RemoveAsync(string name, CancellationToken ct = default);
}

public sealed class SettingsClient(HttpClient httpClient, IHttpContextAccessor httpContextAccessor)
    : ApiClientBase(httpClient, httpContextAccessor), ISettingsClient
{
    private const string _route = "/api/settings";

    public Task<IReadOnlyList<SettingResponse>> GetAllAsync(CancellationToken ct = default)
        => GetListAsync<SettingResponse>(_route, ct);

    public Task<SettingResponse> CreateAsync(SettingRequest request, CancellationToken ct = default)
        => PostForResultAsync<SettingResponse>(_route, request, ct);

    public Task<SettingResponse> UpdateAsync(string name, SettingRequest request, CancellationToken ct = default)
        => PutForResultAsync<SettingResponse>($"{_route}/{Uri.EscapeDataString(name)}", request, ct);

    public Task<bool> RemoveAsync(string name, CancellationToken ct = default)
        => DeleteAsync($"{_route}/{Uri.EscapeDataString(name)}", ct);
}
