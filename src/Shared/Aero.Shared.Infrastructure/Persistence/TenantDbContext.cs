using Aero.Shared.Domain;
using Aero.Shared.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Aero.Shared.Infrastructure.Persistence;

public sealed class TenantDbContext(DbContextOptions<TenantDbContext> options) : DbContext(options)
{
    // EF's migration history table; every system names it so instead of __EFMigrationsHistory.
    public const string MigrationHistoryTable = "MigrationHistory";

    public DbSet<Tenant> TenantSet => Set<Tenant>();
    public DbSet<ClientApp> ClientAppSet => Set<ClientApp>();
    public DbSet<TenantInterface> TenantInterfaceSet => Set<TenantInterface>();
    public DbSet<TenantInterfaceSetting> TenantInterfaceSettingSet => Set<TenantInterfaceSetting>();
    public DbSet<Timezone> TimezoneSet => Set<Timezone>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasPostgresExtension("citext");

        modelBuilder.Entity<Tenant>(entity =>
        {
            entity.ToTable("Tenant");
            entity.HasKey(t => t.Id);
            entity.Property(t => t.Id).HasMaxLength(50).HasColumnType("citext");
            entity.Property(t => t.Name).IsRequired().HasMaxLength(200);
            entity.HasIndex(t => t.IsActive);
        });
        modelBuilder.Entity<ClientApp>(entity =>
        {
            entity.ToTable("ClientApps");
            entity.HasKey(t => new { t.Name, t.TenantId });
            entity.Property(t => t.Name).HasMaxLength(35);
            entity.Property(t => t.TenantId).HasMaxLength(50);
            entity.Property(t => t.Secret).HasMaxLength(128);
            entity.Property(t => t.BeginDateTime);
            entity.Property(t => t.EndDateTime);
            entity.HasOne<Tenant>().WithMany().HasForeignKey(t => t.TenantId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<TenantInterface>(entity =>
        {
            entity.ToTable("TenantInterface");
            entity.HasKey(t => new { t.TenantId, t.InterfaceCode });
            entity.Property(t => t.TenantId).HasMaxLength(50);
            entity.Property(t => t.InterfaceCode).HasMaxLength(20);
            entity.HasOne<Tenant>().WithMany().HasForeignKey(t => t.TenantId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<TenantInterfaceSetting>(entity =>
        {
            entity.ToTable("TenantInterfaceSetting");
            entity.HasKey(s => new { s.TenantId, s.Key });
            entity.Property(s => s.TenantId).HasMaxLength(50).IsRequired();
            entity.Property(s => s.Key).HasMaxLength(100).IsRequired();
            entity.Property(s => s.Value).IsRequired();
            entity.Property(s => s.IsEncrypted).IsRequired();
            entity.HasOne<Tenant>().WithMany().HasForeignKey(s => s.TenantId).OnDelete(DeleteBehavior.Cascade);
        });
        // The time zones to choose from, for a tenant (its *.TimeZone settings) and for Flight's airports.
        modelBuilder.Entity<Timezone>(entity =>
        {
            entity.ToTable("Timezone");
            entity.HasKey(t => t.Code);
            entity.Property(t => t.Code).HasMaxLength(50).HasColumnType("citext");
            entity.Property(t => t.Description).IsRequired().HasMaxLength(100);
        });

        base.OnModelCreating(modelBuilder);
    }
}
