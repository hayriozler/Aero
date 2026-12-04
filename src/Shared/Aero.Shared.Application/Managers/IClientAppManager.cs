namespace Aero.Shared.Application.Managers;

public interface IClientAppManager
{
    // True when the tenant has the client app, it is inside its BeginDateTime/EndDateTime window, and the secret
    // matches the stored hash. The secret itself is never stored, so it cannot be read back.
    Task<bool> VerifyAsync(string tenantId, string clientId, string clientSecret, CancellationToken ct);
}
