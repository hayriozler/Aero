using Aero.Fids.Application.Users;
using Aero.Fids.Contracts.Requests;
using Aero.Fids.Infrastructure.Persistence;
using Aero.Shared.Application.Commands.Logins;
using Aero.Shared.Application.Handlers.Logins;
using Aero.Shared.Application.Services;
using Aero.Shared.Domain;
using Aero.Shared.Domain.Identity;
using Aero.Shared.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Aero.Fids.Tests;

public class RefreshTokenRevocationTests
{
    private static readonly JwtTokenService _tokens = new();

    [Fact]
    public async Task Revoking_a_user_leaves_other_users_tokens_active()
    {
        await using var db = CreateDb();
        var (alice, bob) = await SeedUsersAsync(db);
        await AddTokenAsync(db, alice.Id, "a1");
        await AddTokenAsync(db, alice.Id, "a2");
        await AddTokenAsync(db, bob.Id, "b1");

        var count = await new RefreshTokenRevoker(db).RevokeAllAsync(alice.Id, TestContext.Current.CancellationToken);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Equal(2, count);
        Assert.All(await TokensOfAsync(db, alice.Id), t => Assert.True(t.IsRevoked));
        Assert.All(await TokensOfAsync(db, bob.Id), t => Assert.True(t.IsActive));
    }

    [Fact]
    public async Task Revoking_does_not_save_until_the_caller_does()
    {
        var store = Guid.NewGuid().ToString();
        await using var db = CreateDb(store);
        var (alice, _) = await SeedUsersAsync(db);
        await AddTokenAsync(db, alice.Id, "a1");

        await new RefreshTokenRevoker(db).RevokeAllAsync(alice.Id, TestContext.Current.CancellationToken);

        await using var other = CreateDb(store);
        Assert.All(await TokensOfAsync(other, alice.Id), t => Assert.False(t.IsRevoked));
    }

    [Fact]
    public async Task A_password_reset_revokes_that_users_tokens_only()
    {
        await using var db = CreateDb();
        var (alice, bob) = await SeedUsersAsync(db);
        await AddTokenAsync(db, alice.Id, "a1");
        await AddTokenAsync(db, bob.Id, "b1");

        await Service(db).UpdateAsync(alice.Id, new UpdateFidsUserRequest(["Admin"], true, "new-password"), TestContext.Current.CancellationToken);

        Assert.All(await TokensOfAsync(db, alice.Id), t => Assert.True(t.IsRevoked));
        Assert.All(await TokensOfAsync(db, bob.Id), t => Assert.True(t.IsActive));
    }

    [Fact]
    public async Task Deactivating_a_user_revokes_their_tokens()
    {
        await using var db = CreateDb();
        var (alice, bob) = await SeedUsersAsync(db);
        await AddTokenAsync(db, alice.Id, "a1");
        await AddTokenAsync(db, bob.Id, "b1");

        await Service(db).UpdateAsync(alice.Id, new UpdateFidsUserRequest(["Admin"], false, null), TestContext.Current.CancellationToken);

        Assert.All(await TokensOfAsync(db, alice.Id), t => Assert.True(t.IsRevoked));
        Assert.All(await TokensOfAsync(db, bob.Id), t => Assert.True(t.IsActive));
    }

    [Fact]
    public async Task An_update_without_a_password_or_deactivation_keeps_tokens()
    {
        await using var db = CreateDb();
        var (alice, _) = await SeedUsersAsync(db);
        await AddTokenAsync(db, alice.Id, "a1");

        await Service(db).UpdateAsync(alice.Id, new UpdateFidsUserRequest(["Admin"], true, null), TestContext.Current.CancellationToken);

        Assert.All(await TokensOfAsync(db, alice.Id), t => Assert.True(t.IsActive));
    }

    [Fact]
    public async Task A_revoked_token_is_rejected_by_the_refresh_handler()
    {
        await using var db = CreateDb();
        var (alice, _) = await SeedUsersAsync(db);
        await AddTokenAsync(db, alice.Id, "a1");
        await new RefreshTokenRevoker(db).RevokeAllAsync(alice.Id, TestContext.Current.CancellationToken);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Null(await Refresh(db).HandleAsync(new RefreshTokenCommand("a1"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task An_expired_token_is_rejected_by_the_refresh_handler()
    {
        await using var db = CreateDb();
        var (alice, _) = await SeedUsersAsync(db);
        db.RefreshTokenSet.Add(RefreshToken.Create(alice.Id, _tokens.HashRefreshToken("old"), DateTime.UtcNow.AddMinutes(-1)));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Null(await Refresh(db).HandleAsync(new RefreshTokenCommand("old"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task An_unknown_token_is_rejected_by_the_refresh_handler()
    {
        await using var db = CreateDb();
        await SeedUsersAsync(db);

        Assert.Null(await Refresh(db).HandleAsync(new RefreshTokenCommand("nope"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_token_of_an_inactive_user_is_rejected_by_the_refresh_handler()
    {
        await using var db = CreateDb();
        var (alice, _) = await SeedUsersAsync(db);
        await AddTokenAsync(db, alice.Id, "a1");
        alice.Deactivate();
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Null(await Refresh(db).HandleAsync(new RefreshTokenCommand("a1"), TestContext.Current.CancellationToken));
    }

    private static FidsUserService Service(FidsDbContext db) =>
        new(db, new FakeHasher(), new RefreshTokenRevoker(db));

    private static RefreshTokenCommandHandler Refresh(FidsDbContext db) =>
        new(db, _tokens, new LoginSession(db, _tokens, null!, null!, Options.Create(new JwtOptions()), []));

    private static FidsDbContext CreateDb(string? store = null) =>
        new(new DbContextOptionsBuilder<FidsDbContext>().UseInMemoryDatabase(store ?? Guid.NewGuid().ToString()).Options);

    private static async Task<(User Alice, User Bob)> SeedUsersAsync(FidsDbContext db)
    {
        db.RoleSet.Add(Role.Create("Admin"));
        var alice = User.Create("alice", "hash");
        var bob = User.Create("bob", "hash");
        db.UserSet.AddRange(alice, bob);
        await db.SaveChangesAsync();
        return (alice, bob);
    }

    private static async Task AddTokenAsync(FidsDbContext db, int userId, string raw)
    {
        db.RefreshTokenSet.Add(RefreshToken.Create(userId, _tokens.HashRefreshToken(raw), DateTime.UtcNow.AddDays(7)));
        await db.SaveChangesAsync();
    }

    private static Task<List<RefreshToken>> TokensOfAsync(FidsDbContext db, int userId) =>
        db.RefreshTokenSet.AsNoTracking().Where(t => t.UserId == userId).ToListAsync();

    private sealed class FakeHasher : IPasswordHasherService
    {
        public string Hash(string password) => "hashed:" + password;
        public bool Verify(string password, string hashedPassword) => hashedPassword == "hashed:" + password;
    }
}
