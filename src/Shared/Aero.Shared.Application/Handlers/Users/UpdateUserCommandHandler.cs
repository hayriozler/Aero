using Aero.Shared.Application.Commands.Users;
using Aero.Shared.Application.Persistence;
using Aero.Shared.Contracts.Responses;
using Microsoft.EntityFrameworkCore;

namespace Aero.Shared.Application.Handlers.Users;

public sealed class UpdateUserCommandHandler(IDataStoreContext db) : ICommandHandler<UpdateUserCommand, UserResponse?>
{
    public async Task<UserResponse?> HandleAsync(UpdateUserCommand command, CancellationToken ct)
    {
        var user = await db.UserSet
            .Include(u => u.Roles).ThenInclude(ur => ur.Role)
            .FirstOrDefaultAsync(u => u.Id == command.Id, ct);

        if (user is null) return null;

        user.UpdateProfile(command.RealName);
        await db.SaveChangesAsync(ct);

        var roles = user.Roles.Where(ur => ur.Role is not null).Select(ur => ur.Role!.Id).ToList();
        return new(user.Id, user.Username, user.RealName, user.IsActive, user.ExpirationDate,
            roles, user.CreatedAt, user.CreatedBy, user.UpdatedAt, user.UpdatedBy);
    }
}
