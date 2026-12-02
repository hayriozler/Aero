using Aero.Scanner.Contracts.Dtos;
using Aero.Scanner.Contracts.Requests;
using Aero.Shared.Contracts.Requests;
using Aero.Shared.Contracts.Responses;

namespace Aero.Scanner.WebApp.Services;

public sealed class UserApiClient(HttpClient http)
{
    public async Task<IReadOnlyList<ScannerUserDto>> GetAllAsync(CancellationToken ct = default)
    {
        var response = await http.GetAsync("/api/users", ct);
        if (!response.IsSuccessStatusCode) return [];
        var wrapped = await response.Content.ReadFromJsonAsync<ApiResponse<List<ScannerUserDto>>>(ct);
        return wrapped?.Data ?? [];
    }

    public async Task<(bool Success, ScannerUserDto? Data, string? Error)> CreateAsync(
        ScannerCreateUserRequest request, CancellationToken ct = default)
    {
        var response = await http.PostAsJsonAsync("/api/users", request, ct);
        if (response.IsSuccessStatusCode)
            return (true, (await response.Content.ReadFromJsonAsync<ApiResponse<ScannerUserDto>>(ct))?.Data, null);
        return (false, null, await response.ReadApiErrorAsync(ct));
    }

    public async Task<(bool Success, ScannerUserDto? Data, string? Error)> UpdateAsync(
        int id, ScannerUpdateUserRequest request, CancellationToken ct = default)
    {
        var response = await http.PutAsJsonAsync($"/api/users/{id}", request, ct);
        if (response.IsSuccessStatusCode)
            return (true, (await response.Content.ReadFromJsonAsync<ApiResponse<ScannerUserDto>>(ct))?.Data, null);
        return (false, null, await response.ReadApiErrorAsync(ct));
    }

    /// <summary>DELETE deactivates the user and revokes refresh tokens; there is no hard delete.</summary>
    public async Task<(bool Success, string? Error)> DeactivateAsync(int id, CancellationToken ct = default)
    {
        var response = await http.DeleteAsync($"/api/users/{id}", ct);
        if (response.IsSuccessStatusCode) return (true, null);
        return (false, await response.ReadApiErrorAsync(ct));
    }

    public async Task<(bool Success, string? Error)> ResetPasswordAsync(
        int id, AdminResetPasswordRequest request, CancellationToken ct = default)
    {
        var response = await http.PostAsJsonAsync($"/api/users/{id}/reset-password", request, ct);
        if (response.IsSuccessStatusCode) return (true, null);
        return (false, await response.ReadApiErrorAsync(ct));
    }
}
