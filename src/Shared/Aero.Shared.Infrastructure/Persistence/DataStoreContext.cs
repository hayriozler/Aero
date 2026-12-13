using Aero.Shared.Application.Persistence;
using Aero.Shared.Domain;
using Aero.Shared.Domain.Identity;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Aero.Shared.Infrastructure.Persistence;

public abstract class DataStoreContext(DbContextOptions options)
    : DbContext(options), IDataStoreContext
{
    public DbSet<User> UserSet => Set<User>();
    public DbSet<AeroConfiguration> AeroConfigurationSet => Set<AeroConfiguration>();

    public DbSet<Role> RoleSet => Set<Role>();

    public DbSet<UserRole> UserRoleSet => Set<UserRole>();

    public DbSet<Permission> PermissionSet => Set<Permission>();

    public DbSet<RolePermission> RolePermissionSet => Set<RolePermission>();
    public DbSet<RefreshToken> RefreshTokenSet => Set<RefreshToken>();
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(GetType().Assembly);
    }
    // The one place where audit fields are stamped. Every save goes through these two overloads, so this also covers
    // contexts built without the audit interceptor (FIDS, migrators, tools).
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        StampAuditFields();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        StampAuditFields();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void StampAuditFields()
    {
        // HttpContextAccessor keeps the request in a static AsyncLocal, so a new one reads the current request.
        var user = AuditUser.Name(new HttpContextAccessor().HttpContext);
        var now = DateTimeOffset.UtcNow;
        foreach (var entry in ChangeTracker.Entries<IAuditable>())
        {
            if (entry.State == EntityState.Added)
                entry.Entity.StampCreated(user, now);
            else if (entry.State == EntityState.Modified)
                entry.Entity.StampModified(user, now);
        }
    }

    public IQueryable<TEntity> Query<TEntity>() where TEntity : class => Set<TEntity>();
    public async ValueTask<TEntity?> FindAsync<TEntity>(string id, CancellationToken ct) where TEntity : class
        => await Set<TEntity>().FindAsync([id], ct);
    public void AddEntity<TEntity>(TEntity entity)
        where TEntity : class => Set<TEntity>().Add(entity);
    public void RemoveEntity<TEntity>(TEntity entity)
        where TEntity : class => Set<TEntity>().Remove(entity);
}
