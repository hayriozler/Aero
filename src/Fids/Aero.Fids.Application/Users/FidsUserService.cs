using Aero.Fids.Application.Persistence;
using Aero.Fids.Contracts.Requests;
using Aero.Fids.Contracts.Responses;
using Aero.Fids.Domain;
using Aero.Fids.Domain.Identities;
using Aero.Shared.Application.Services;
using Aero.Shared.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace Aero.Fids.Application.Users;

public sealed class FidsUserService(IFidsDbContext db, IPasswordHasherService passwordHasher, IRefreshTokenRevoker revoker) : IFidsUserService
{
    public async Task<IReadOnlyList<FidsUserResponse>> ListAsync(CancellationToken ct) =>
        [.. (await db.UserSet.AsNoTracking().Include(u => u.Roles).OrderBy(u => u.Username).ToListAsync(ct)).Select(ToResponse)];

    public async Task<FidsUserResponse> CreateAsync(CreateFidsUserRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Username))
            throw new FidsValidationException("Username is required.");

        if (string.IsNullOrWhiteSpace(request.Password) || request.Password.Length < 6)
            throw new FidsValidationException("Password must be at least 6 characters.");

        if (await db.UserSet.AnyAsync(u => u.Username == request.Username, ct))
            throw new FidsValidationException($"Username '{request.Username}' is already taken.");

        var roles = ValidateRoles(request.Roles);
        await EnsureRolesExistAsync(roles, ct);

        var created = User.Create(request.Username, passwordHasher.Hash(request.Password));
        foreach (var role in roles)
            created.AssignRole(role);
        db.UserSet.Add(created);
        await db.SaveChangesAsync(ct);

        return ToResponse(created);
    }

    public async Task<FidsUserResponse?> UpdateAsync(int id, UpdateFidsUserRequest request, CancellationToken ct)
    {
        var existing = await db.UserSet.Include(u => u.Roles).FirstOrDefaultAsync(u => u.Id == id, ct);
        if (existing is null)
            return null;

        var roles = ValidateRoles(request.Roles);

        var revokeTokens = !request.IsActive;
        if (!string.IsNullOrWhiteSpace(request.NewPassword))
        {
            if (request.NewPassword.Length < 6)
                throw new FidsValidationException("Password must be at least 6 characters.");

            existing.UpdatePassword(passwordHasher.Hash(request.NewPassword));
            revokeTokens = true;
        }

        await EnsureRolesExistAsync(roles, ct);
        foreach (var removed in existing.Roles.Select(r => r.RoleName).Except(roles).ToList())
            existing.RemoveRole(removed);
        foreach (var role in roles)
            existing.AssignRole(role);

        if (request.IsActive)
            existing.Activate();
        else
            existing.Deactivate();

        if (revokeTokens)
            await revoker.RevokeAllAsync(existing.Id, ct);

        await db.SaveChangesAsync(ct);

        return ToResponse(existing);
    }

    public async Task<bool> DeleteAsync(int id, CancellationToken ct)
    {
        var existing = await db.UserSet.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (existing is null)
            return false;

        db.UserSet.Remove(existing);
        await db.SaveChangesAsync(ct);

        return true;
    }

    private static List<string> ValidateRoles(IReadOnlyList<string>? requested)
    {
        var roles = requested?.Distinct().ToList() ?? [];
        if (roles.Count == 0)
            throw new FidsValidationException("Select at least one role.");

        var unknown = roles.Except(FidsRoles.All).ToList();
        if (unknown.Count > 0)
            throw new FidsValidationException($"Unknown role(s): {string.Join(", ", unknown)}.");

        return roles;
    }

    // UserRoles has a foreign key to Roles, so a role needs its row before it can be assigned.
    private async Task EnsureRolesExistAsync(List<string> roles, CancellationToken ct)
    {
        var existing = await db.RoleSet.Where(r => roles.Contains(r.Id)).Select(r => r.Id).ToListAsync(ct);
        foreach (var missing in roles.Except(existing))
            db.RoleSet.Add(Role.Create(missing));
    }

    private static FidsUserResponse ToResponse(User u) => new(u.Id, u.Username, u.Roles.Select(s => s.RoleName).ToList().AsReadOnly(), u.IsActive);
}
