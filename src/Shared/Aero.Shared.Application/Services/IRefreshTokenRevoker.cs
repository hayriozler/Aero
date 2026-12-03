namespace Aero.Shared.Application.Services;

public interface IRefreshTokenRevoker
{
    // Marks the user's active refresh tokens revoked. The caller saves, so it is atomic with the change that needs it.
    Task<int> RevokeAllAsync(int userId, CancellationToken ct);
}
