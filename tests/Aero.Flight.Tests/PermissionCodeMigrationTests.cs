using Aero.Flight.Domain.Identity;
using Aero.Flight.Infrastructure.Persistence;
using Aero.Shared.Domain.Identity;
using Aero.Shared.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;

namespace Aero.Flight.Tests;

/// <summary>Roles that hold a retired write or manage code get the per-action codes that replace it (own PostgreSQL container).</summary>
[Trait("Kind", "Postgres")]
public class PermissionCodeMigrationTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly IReadOnlyDictionary<string, string[]> _replaced =
        Permissions.Replaced.Concat(FlightPermissions.Replaced).ToDictionary(p => p.Key, p => p.Value);

    [Fact]
    public async Task Old_codes_become_per_action_codes_and_a_second_run_changes_nothing()
    {
        await using var container = await StartAsync();
        await using var db = new AeroFlightDbContext(new DbContextOptionsBuilder<AeroFlightDbContext>()
            .UseNpgsql(container.GetConnectionString(), npgsql => npgsql.MigrationsAssembly("Aero.Flight.Migrations")).Options);
        await db.Database.MigrateAsync(Ct);

        foreach (var code in _replaced.Keys.Concat(Permissions.All.Select(p => p.Code)).Concat(FlightPermissions.All.Select(p => p.Code)))
            db.PermissionSet.Add(Permission.Create(code, code));
        foreach (var role in new[] { "Editor", "Boss", "Reader", "Nobody" })
            db.RoleSet.Add(Role.Create(role));
        await db.SaveChangesAsync(Ct);
        Grant(db, "Editor", "flight.view", "flight.write", "rule.manage");
        Grant(db, "Boss", "user.manage", "role.manage", "settings.manage", "seasonalflightschedule.write", "Metadata.view");
        Grant(db, "Reader", "flight.view", "rule.view");
        await db.SaveChangesAsync(Ct);

        await PermissionCodeMigrator.ReplaceAsync(db, _replaced, Ct);
        var first = await SnapshotAsync(db);
        await PermissionCodeMigrator.ReplaceAsync(db, _replaced, Ct);

        Assert.Equal(first, await SnapshotAsync(db));
        Assert.Equal(
            ["flight.create", "flight.delete", "flight.update", "flight.view", "rule.create", "rule.delete", "rule.update", "rule.view"],
            first["Editor"]);
        Assert.Equal(
            ["Metadata.view", "role.create", "role.delete", "role.update", "role.view", "seasonalflightschedule.create",
             "seasonalflightschedule.delete", "seasonalflightschedule.update", "settings.create", "settings.delete", "settings.update",
             "settings.view", "user.create", "user.delete", "user.update", "user.view"],
            first["Boss"]);
        Assert.Equal(["flight.view", "rule.view"], first["Reader"]);
        Assert.False(first.ContainsKey("Nobody"));
        Assert.Empty(await db.PermissionSet.Where(p => _replaced.Keys.Contains(p.Code)).ToListAsync(Ct));
        Assert.Equal(Permissions.All.Count + FlightPermissions.All.Count, await db.PermissionSet.CountAsync(Ct));
    }

    private static void Grant(AeroFlightDbContext db, string role, params string[] codes)
    {
        foreach (var code in codes)
            db.RolePermissionSet.Add(RolePermission.Create(role, code));
    }

    private static async Task<Dictionary<string, string[]>> SnapshotAsync(AeroFlightDbContext db) =>
        (await db.RolePermissionSet.AsNoTracking().ToListAsync(Ct))
            .GroupBy(rp => rp.RoleName)
            .ToDictionary(g => g.Key, g => g.Select(rp => rp.PermissionCode).Order(StringComparer.Ordinal).ToArray());

    private static async Task<PostgreSqlContainer> StartAsync()
    {
        try
        {
            Environment.SetEnvironmentVariable("TESTCONTAINERS_RYUK_DISABLED", "true");
            var container = new PostgreSqlBuilder("postgres:17-alpine").Build();
            await container.StartAsync(Ct);
            return container;
        }
        catch (Exception ex)
        {
            Assert.Skip("PostgreSQL container could not be started (is Docker running?): " + ex.Message);
            throw;
        }
    }
}
