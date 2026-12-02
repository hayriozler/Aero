using Aero.Shared.Domain.Identity;

namespace Aero.Shared.Application.Services;

// Extension point for hosts that need extra claims in the access token (and in the login response).
// No provider is registered by default, so Flight and Fids tokens are unchanged.
public interface ILoginClaimsProvider
{
    Task<IReadOnlyDictionary<string, string>> GetClaimsAsync(User user, CancellationToken ct);
}
