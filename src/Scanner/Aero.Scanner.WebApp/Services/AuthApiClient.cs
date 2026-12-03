using Aero.Shared.Contracts.Requests;
using Aero.Shared.Contracts.Responses;

namespace Aero.Scanner.WebApp.Services;

public sealed class AuthApiClient(HttpClient client)
{
    public async Task<LoginResponse?> LoginAsync(string tenantId, string username, string password, CancellationToken ct = default)
    {
        using var request = SessionPrincipalFactory.PostWithTenant("/api/auth/login", new LoginRequest(username, password), tenantId);
        var response = await client.SendAsync(request, ct);

        if (!response.IsSuccessStatusCode) return null;
        var wrapped = await response.Content.ReadFromJsonAsync<ApiResponse<LoginResponse>>(ct);
        return wrapped?.Data;
    }

    public async Task<bool> ChangePasswordAsync(string currentPassword, string newPassword, CancellationToken ct = default)
    {
        var response = await client.PostAsJsonAsync("/api/auth/change-password",
            new ChangePasswordRequest(currentPassword, newPassword), ct);
        return response.IsSuccessStatusCode;
    }
}
