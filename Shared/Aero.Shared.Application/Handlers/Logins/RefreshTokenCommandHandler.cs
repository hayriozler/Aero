using Aero.Shared.Application.Commands.Logins;
using Aero.Shared.Contracts.Responses;
using Aero.Shared.Application.Persistence;
using Aero.Shared.Application.Services;
using Microsoft.EntityFrameworkCore;

namespace Aero.Shared.Application.Handlers.Logins;

public sealed class RefreshTokenCommandHandler(
    IDataStoreContext db,
    IJwtTokenService tokens,
    LoginSession session) : ICommandHandler<RefreshTokenCommand, LoginResponse?>
{
    public async Task<LoginResponse?> HandleAsync(RefreshTokenCommand command, CancellationToken ct)
    {
        var hash = tokens.HashRefreshToken(command.RefreshToken ?? string.Empty);
        var existing = await db.RefreshTokenSet
            .Include(t => t.User).ThenInclude(u => u.Roles)
            .FirstOrDefaultAsync(t => t.TokenHash == hash, ct);

        if (existing is null || !existing.IsActive || !existing.User.IsActive)
            return null;

        // Conditional update: of two simultaneous refreshes with the same token only one changes a row.
        var claimed = await db.RefreshTokenSet
            .Where(t => t.Id == existing.Id && t.RevokedAt == null)
            .ExecuteUpdateAsync(t => t.SetProperty(x => x.RevokedAt, DateTime.UtcNow), ct);
        if (claimed == 0)
            return null;

        return await session.IssueAsync(existing.User, ct);
    }
}
