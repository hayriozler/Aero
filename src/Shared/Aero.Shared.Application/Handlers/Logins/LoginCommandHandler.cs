using Aero.Shared.Application.Commands.Logins;
using Aero.Shared.Application.Persistence;
using Aero.Shared.Application.Services;
using Aero.Shared.Contracts.Responses;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Aero.Shared.Application.Handlers.Logins;

public sealed class LoginCommandHandler(
    IDataStoreContext db,
    IPasswordHasherService passwordHasher,
    IRefreshTokenRevoker revoker,
    LoginSession session,
    ILogger<LoginCommandHandler> logger) : ICommandHandler<LoginCommand, LoginResponse?>
{
    public async Task<LoginResponse?> HandleAsync(LoginCommand command, CancellationToken ct)
    {
        var username = command.Username?.Trim().ToLowerInvariant() ?? string.Empty;
        var user = await db.UserSet
            .Include(u => u.Roles)
            .FirstOrDefaultAsync(u => u.Username == username && u.IsActive, ct);

        if (user is null || !passwordHasher.Verify(command.Password ?? string.Empty, user.PasswordHash))
        {
            // The user name is logged, the password never. The log does not say which of the two was wrong.
            logger.LogWarning("Failed login for user {Username}", Truncate(username));
            return null;
        }

        user.RecordLogin();

        await revoker.RevokeAllAsync(user.Id, ct);

        return await session.IssueAsync(user, ct);
    }

    private static string Truncate(string value) => value.Length <= 64 ? value : value[..64];
}
