using Aero.Shared.Application.Commands.Logins;
using Aero.Shared.Contracts.Responses;
using Aero.Shared.Application.Persistence;
using Aero.Shared.Application.Services;
using Microsoft.EntityFrameworkCore;

namespace Aero.Shared.Application.Handlers.Logins;

public sealed class LoginCommandHandler(
    IDataStoreContext db,
    IPasswordHasherService passwordHasher,
    LoginSession session) : ICommandHandler<LoginCommand, LoginResponse?>
{
    public async Task<LoginResponse?> HandleAsync(LoginCommand command, CancellationToken ct)
    {
        var username = command.Username?.Trim().ToLowerInvariant() ?? string.Empty;
        var user = await db.UserSet
            .Include(u => u.Roles)
            .FirstOrDefaultAsync(u => u.Username.ToLower() == username && u.IsActive, ct);

        if (user is null || !passwordHasher.Verify(command.Password ?? string.Empty, user.PasswordHash))
            return null;

        user.RecordLogin();

        await db.RefreshTokenSet
            .Where(t => t.UserId == user.Id && t.RevokedAt == null)
            .ExecuteUpdateAsync(t => t.SetProperty(x => x.RevokedAt, DateTime.UtcNow), ct);

        return await session.IssueAsync(user, ct);
    }
}
