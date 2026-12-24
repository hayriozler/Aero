using Aero.Shared.Contracts.Tenancy;
using Aero.Flight.Contracts.Responses.Metadatas;
using Aero.Flight.Web.Services.Identity;
using Aero.Flight.Web.Services.Metadatas;

namespace Aero.Flight.Web.Services;

public sealed class ApiClient(HttpClient httpClient, IHttpContextAccessor httpContextAccessor)
    : ApiClientBase(httpClient, httpContextAccessor), IApiClient
{
    public async Task<LoginResult?> LoginAsync(string tenantId, string username, string password, CancellationToken ct = default)
    {
        using var response = await Http.PostAsJsonAsync(
            $"/{Uri.EscapeDataString(tenantId)}/api/auth/login", new { username, password }, JsonOptions, ct);

        if (!response.IsSuccessStatusCode)
            return null;

        var envelope = await response.Content.ReadFromJsonAsync<ApiResponse<LoginResult>>(JsonOptions, ct);
        return envelope?.Data;
    }

    // Anonymous, no tenant segment. When the list cannot be read the login screen keeps asking for the tenant.
    public async Task<IReadOnlyList<LoginTenant>> GetLoginTenantsAsync(CancellationToken ct = default)
    {
        try
        {
            using var response = await Http.GetAsync("/api/auth/tenants", ct);
            if (!response.IsSuccessStatusCode)
                return [];

            var envelope = await response.Content.ReadFromJsonAsync<ApiResponse<List<LoginTenant>>>(JsonOptions, ct);
            return envelope?.Data ?? [];
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            return [];
        }
    }

    public Task<IReadOnlyList<GateResponse>> GetGatesAsync(CancellationToken ct = default)
        => GetListAsync<GateResponse>(MetadataCatalog.RouteOf("gates"), ct);

    public Task<IReadOnlyList<AirlineResponse>> GetAirlinesAsync(CancellationToken ct = default)
        => GetListAsync<AirlineResponse>(MetadataCatalog.RouteOf("airlines"), ct);

    public Task<IReadOnlyList<AircraftResponse>> GetAircraftsAsync(CancellationToken ct = default)
        => GetListAsync<AircraftResponse>(MetadataCatalog.RouteOf("aircraft"), ct);

    public Task<IReadOnlyList<AircraftTypeResponse>> GetAircraftTypesAsync(CancellationToken ct = default)
        => GetListAsync<AircraftTypeResponse>(MetadataCatalog.RouteOf("aircrafttypes"), ct);

    public Task<IReadOnlyList<RoleDto>> GetRolesAsync(CancellationToken ct = default)
        => GetListAsync<RoleDto>("/api/roles", ct);

    public Task<IReadOnlyList<UserDto>> GetUsersAsync(CancellationToken ct = default)
        => GetListAsync<UserDto>("/api/users", ct);

    public Task<UserDto> CreateUserAsync(string username, string password, string? realName, CancellationToken ct = default)
        => PostForResultAsync<UserDto>("/api/users", new { username, password, realName }, ct);

    public Task<RoleDto> CreateRoleAsync(string name, string? description, CancellationToken ct = default)
        => PostForResultAsync<RoleDto>("/api/roles", new { name, description }, ct);

    public Task<IReadOnlyList<PermissionDto>> GetPermissionsAsync(CancellationToken ct = default)
        => GetListAsync<PermissionDto>("/api/permissions", ct);

    public Task<IReadOnlyList<string>> GetRolePermissionsAsync(string roleName, CancellationToken ct = default)
        => GetListAsync<string>($"{RoleUri(roleName)}/permissions", ct);

    public Task SetRolePermissionsAsync(string roleName, IReadOnlyList<string> permissionCodes, CancellationToken ct = default)
        => SendAsync(HttpMethod.Put, $"{RoleUri(roleName)}/permissions", new { permissionCodes }, ct);

    public Task AssignUserRoleAsync(int userId, string roleName, CancellationToken ct = default)
        => SendAsync(HttpMethod.Post, $"/api/users/{userId}/roles", new { roleName }, ct);

    public Task RemoveUserRoleAsync(int userId, string roleName, CancellationToken ct = default)
        => SendAsync(HttpMethod.Delete, $"/api/users/{userId}/roles/{Uri.EscapeDataString(roleName)}", null, ct);

    public Task<bool> DeleteUserAsync(int userId, CancellationToken ct = default)
        => DeleteAsync($"/api/users/{userId}", ct);

    public Task<bool> DeleteRoleAsync(string roleName, CancellationToken ct = default)
        => DeleteAsync(RoleUri(roleName), ct);

    public Task<IReadOnlyList<AuditEntryDto>> GetUserAuditAsync(int userId, CancellationToken ct = default)
        => GetListAsync<AuditEntryDto>($"/api/users/{userId}/audit", ct);

    public Task<IReadOnlyList<AuditEntryDto>> GetRoleAuditAsync(string roleName, CancellationToken ct = default)
        => GetListAsync<AuditEntryDto>($"{RoleUri(roleName)}/audit", ct);

    private static string RoleUri(string roleName) => $"/api/roles/{Uri.EscapeDataString(roleName)}";
}
