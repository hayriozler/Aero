using Aero.Fids.Infrastructure.Persistence;
using Aero.Shared.Application.Commands.RolePermissions;
using Aero.Shared.Application.Handlers.RolePermissions;
using Aero.Shared.Domain.Enums;
using Aero.Shared.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace Aero.Fids.Tests;

/// <summary>
/// Setting a role's permissions used to delete them all and add none. These tests run the real handler
/// against the Fids context on the EF in-memory provider.
/// </summary>
public class RolePermissionsTests
{
    [Fact]
    public async Task Setting_permissions_adds_them_to_the_role()
    {
        await using var db = await CreateDbAsync();

        var result = await new SetRolePermissionsCommandHandler(db).HandleAsync(
            new SetRolePermissionsCommand("Operator", ["user.manage", "role.manage"]), TestContext.Current.CancellationToken);

        Assert.Equal(SetRolePermissionsStatus.Updated, result.Status);
        Assert.Equal(["role.manage", "user.manage"], await CodesAsync(db, "Operator"));
    }

    [Fact]
    public async Task Setting_permissions_replaces_the_old_set_and_keeps_the_ones_that_stay()
    {
        await using var db = await CreateDbAsync();
        db.RolePermissionSet.Add(RolePermission.Create("Operator", "user.manage"));
        db.RolePermissionSet.Add(RolePermission.Create("Operator", "flight.view"));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        var handler = new SetRolePermissionsCommandHandler(db);

        var result = await handler.HandleAsync(new SetRolePermissionsCommand("Operator", ["flight.view", "role.manage"]), TestContext.Current.CancellationToken);

        Assert.Equal(SetRolePermissionsStatus.Updated, result.Status);
        Assert.Equal(["flight.view", "role.manage"], await CodesAsync(db, "Operator"));
    }

    [Fact]
    public async Task An_empty_list_clears_the_role()
    {
        await using var db = await CreateDbAsync();
        db.RolePermissionSet.Add(RolePermission.Create("Operator", "user.manage"));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var result = await new SetRolePermissionsCommandHandler(db).HandleAsync(new SetRolePermissionsCommand("Operator", []), TestContext.Current.CancellationToken);

        Assert.Equal(SetRolePermissionsStatus.Updated, result.Status);
        Assert.Empty(await CodesAsync(db, "Operator"));
    }

    [Fact]
    public async Task Codes_are_matched_without_regard_to_case_and_stored_as_in_the_catalog()
    {
        await using var db = await CreateDbAsync();

        await new SetRolePermissionsCommandHandler(db).HandleAsync(
            new SetRolePermissionsCommand("Operator", ["USER.MANAGE", "user.manage"]), TestContext.Current.CancellationToken);

        Assert.Equal(["user.manage"], await CodesAsync(db, "Operator"));
    }

    [Fact]
    public async Task An_unknown_code_changes_nothing_and_is_reported()
    {
        await using var db = await CreateDbAsync();
        db.RolePermissionSet.Add(RolePermission.Create("Operator", "user.manage"));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var result = await new SetRolePermissionsCommandHandler(db).HandleAsync(
            new SetRolePermissionsCommand("Operator", ["role.manage", "no.such.permission"]), TestContext.Current.CancellationToken);

        Assert.Equal(SetRolePermissionsStatus.UnknownPermissions, result.Status);
        Assert.Equal(["no.such.permission"], result.UnknownCodes);
        Assert.Equal(["user.manage"], await CodesAsync(db, "Operator"));
    }

    [Fact]
    public async Task The_Admin_role_is_protected()
    {
        await using var db = await CreateDbAsync();

        var result = await new SetRolePermissionsCommandHandler(db).HandleAsync(
            new SetRolePermissionsCommand("Admin", ["user.manage"]), TestContext.Current.CancellationToken);

        Assert.Equal(SetRolePermissionsStatus.Protected, result.Status);
        Assert.Empty(await CodesAsync(db, "Admin"));
    }

    [Fact]
    public async Task A_missing_role_is_reported()
    {
        await using var db = await CreateDbAsync();

        var result = await new SetRolePermissionsCommandHandler(db).HandleAsync(
            new SetRolePermissionsCommand("Nobody", ["user.manage"]), TestContext.Current.CancellationToken);

        Assert.Equal(SetRolePermissionsStatus.RoleNotFound, result.Status);
    }

    private static async Task<FidsDbContext> CreateDbAsync()
    {
        var options = new DbContextOptionsBuilder<FidsDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        var db = new FidsDbContext(options);

        db.RoleSet.Add(Role.Create("Admin"));
        db.RoleSet.Add(Role.Create("Operator"));
        db.PermissionSet.Add(Permission.Create("user.manage"));
        db.PermissionSet.Add(Permission.Create("role.manage"));
        db.PermissionSet.Add(Permission.Create("flight.view"));
        await db.SaveChangesAsync();
        return db;
    }

    private static async Task<List<string>> CodesAsync(FidsDbContext db, string role) =>
        await db.RolePermissionSet.Where(rp => rp.RoleName == role).Select(rp => rp.PermissionCode).OrderBy(c => c).ToListAsync();
}
