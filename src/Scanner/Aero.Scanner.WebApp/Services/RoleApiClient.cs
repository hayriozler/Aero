using Aero.Shared.Contracts.Requests;
using Aero.Shared.Contracts.Responses;

namespace Aero.Scanner.WebApp.Services;

/// <summary>Permission as served by GET /api/permissions (read-only list of code constants).</summary>
public sealed record PermissionInfo(string Code, string? Description);

/// <summary>Body of POST /api/roles (Shared CreateRoleCommand).</summary>
public sealed record CreateRoleBody(string Name, string? Description);

/// <summary>Body of PUT /api/roles/{name}; the route name wins.</summary>
public sealed record UpdateRoleBody(string? Description);

public sealed class RoleApiClient(HttpClient http)
{
    public async Task<IReadOnlyList<RoleResponse>> GetAllAsync(CancellationToken ct = default)
    {
        var response = await http.GetAsync("/api/roles", ct);
        if (!response.IsSuccessStatusCode) return [];
        var wrapped = await response.Content.ReadFromJsonAsync<ApiResponse<List<RoleResponse>>>(ct);
        return wrapped?.Data ?? [];
    }

    public async Task<IReadOnlyList<PermissionInfo>> GetPermissionsAsync(CancellationToken ct = default)
    {
        var response = await http.GetAsync("/api/permissions", ct);
        if (!response.IsSuccessStatusCode) return [];
        var wrapped = await response.Content.ReadFromJsonAsync<ApiResponse<List<PermissionInfo>>>(ct);
        return wrapped?.Data ?? [];
    }

    public async Task<IReadOnlyList<string>> GetRolePermissionsAsync(string roleName, CancellationToken ct = default)
    {
        var response = await http.GetAsync($"/api/roles/{Uri.EscapeDataString(roleName)}/permissions", ct);
        if (!response.IsSuccessStatusCode) return [];
        var wrapped = await response.Content.ReadFromJsonAsync<ApiResponse<List<string>>>(ct);
        return wrapped?.Data ?? [];
    }

    public async Task<(bool Success, string? Error)> SetRolePermissionsAsync(
        string roleName, IReadOnlyList<string> permissionCodes, CancellationToken ct = default)
    {
        var response = await http.PutAsJsonAsync($"/api/roles/{Uri.EscapeDataString(roleName)}/permissions",
            new SetPermissionsRequest(permissionCodes), ct);
        if (response.IsSuccessStatusCode) return (true, null);
        return (false, await response.ReadApiErrorAsync(ct));
    }

    public async Task<(bool Success, RoleResponse? Data, string? Error)> CreateAsync(
        CreateRoleBody request, CancellationToken ct = default)
    {
        var response = await http.PostAsJsonAsync("/api/roles", request, ct);
        if (response.IsSuccessStatusCode)
            return (true, (await response.Content.ReadFromJsonAsync<ApiResponse<RoleResponse>>(ct))?.Data, null);
        return (false, null, await response.ReadApiErrorAsync(ct));
    }

    public async Task<(bool Success, RoleResponse? Data, string? Error)> UpdateAsync(
        string roleName, UpdateRoleBody request, CancellationToken ct = default)
    {
        var response = await http.PutAsJsonAsync($"/api/roles/{Uri.EscapeDataString(roleName)}", request, ct);
        if (response.IsSuccessStatusCode)
            return (true, (await response.Content.ReadFromJsonAsync<ApiResponse<RoleResponse>>(ct))?.Data, null);
        return (false, null, await response.ReadApiErrorAsync(ct));
    }

    public async Task<(bool Success, string? Error)> DeleteAsync(string roleName, CancellationToken ct = default)
    {
        var response = await http.DeleteAsync($"/api/roles/{Uri.EscapeDataString(roleName)}", ct);
        if (response.IsSuccessStatusCode) return (true, null);
        return (false, await response.ReadApiErrorAsync(ct));
    }
}
