using Aero.Fids.Domain.Boards;
using Aero.Fids.Domain.Flights;
using Aero.Fids.Domain.Settings;
using Aero.Fids.Domain.Signages;
using Aero.Shared.Domain.Identity;
using Aero.Shared.Infrastructure.Persistence;
using Aero.Fids.Application.Persistence;
using Aero.Shared.Application.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aero.Fids.Infrastructure.Persistence;

public sealed class FidsDbContext(DbContextOptions<FidsDbContext> options) : DataStoreContext(options), IFidsDbContext
{
    public DbSet<User> FidsUserSet => Set<User>();
    public DbSet<DisplayClient> DisplayClientSet => Set<DisplayClient>();
    public DbSet<FidsSetting> FidsSettingSet => Set<FidsSetting>();
    public DbSet<FieldMapping> FieldMappingSet => Set<FieldMapping>();
    public DbSet<StatusMapping> StatusMappingSet => Set<StatusMapping>();
    public DbSet<SignageImage> SignageImageSet => Set<SignageImage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>(entity =>
        {
            entity.ToTable("Users");
            entity.HasKey(u => u.Id);
            entity.Property(u => u.Username).IsRequired().HasMaxLength(100);
            entity.HasIndex(u => u.Username).IsUnique();
            entity.Property(u => u.PasswordHash).IsRequired().HasMaxLength(200);
        });

        modelBuilder.Entity<Role>(entity =>
        {
            entity.ToTable("Roles");
            entity.HasKey(r => r.Id);
            entity.Property(r => r.Id).HasColumnName("Name").HasMaxLength(50);
        });

        // Many-to-many between users and roles.
        modelBuilder.Entity<UserRole>(entity =>
        {
            entity.ToTable("UserRoles");
            entity.HasKey(ur => new { ur.UserId, ur.RoleName });
            entity.Property(ur => ur.RoleName).HasMaxLength(50);
            entity.HasOne(ur => ur.User).WithMany(u => u.Roles).HasForeignKey(ur => ur.UserId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(ur => ur.Role).WithMany(r => r.UserRoles).HasForeignKey(ur => ur.RoleName).OnDelete(DeleteBehavior.Restrict);
        });

        // DataStoreContext exposes these sets too, so EF needs their keys.
        modelBuilder.Entity<Permission>().HasKey(p => p.Code);
        modelBuilder.Entity<RolePermission>().HasKey(rp => new { rp.RoleName, rp.PermissionCode });

        modelBuilder.Entity<DisplayClient>(entity =>
        {
            entity.ToTable("DisplayClient");
            entity.HasKey(d => d.Id);
            entity.Property(d => d.Name).IsRequired().HasMaxLength(100);
            entity.HasIndex(d => d.Name).IsUnique();
            entity.Property(d => d.Type).IsRequired().HasMaxLength(20);
            entity.Property(d => d.ResourceCode).HasMaxLength(20);
            entity.Property(d => d.Location).HasMaxLength(200);
            entity.Property(d => d.BankName).HasMaxLength(100);
            entity.Property(d => d.IsActive).HasDefaultValue(true);
        });

        modelBuilder.Entity<FieldMapping>(entity =>
        {
            entity.ToTable("FieldMapping");
            entity.HasKey(f => f.Id);
            entity.Property(f => f.TargetField).IsRequired().HasMaxLength(30);
            entity.Property(f => f.FlightType).HasMaxLength(20);
            entity.Property(f => f.SourcePath).IsRequired().HasMaxLength(200);
            entity.Property(f => f.RuleOperator).HasMaxLength(20);
            entity.Property(f => f.RuleValue).HasMaxLength(200);
            // Not DB-unique — Postgres treats NULL FlightType as distinct, so "one default row per
            // target" is enforced in FieldMappingService instead. This index is just for lookups.
            entity.HasIndex(f => new { f.TargetField, f.FlightType });
        });

        modelBuilder.Entity<StatusMapping>(entity =>
        {
            entity.ToTable("StatusMapping");
            entity.HasKey(s => s.Id);
            entity.Property(s => s.Dimension).IsRequired().HasMaxLength(20);
            entity.Property(s => s.FlightType).HasMaxLength(20);
            entity.Property(s => s.ExternalValue).IsRequired().HasMaxLength(50);
            entity.Property(s => s.InternalValue).IsRequired().HasMaxLength(20);
            // Not DB-unique — Postgres treats NULL FlightType as distinct, so "one row per
            // (Dimension, FlightType, ExternalValue)" is enforced in StatusMappingService instead.
            entity.HasIndex(s => new { s.Dimension, s.FlightType, s.ExternalValue });
        });

        modelBuilder.Entity<SignageImage>(entity =>
        {
            entity.ToTable("SignageImage");
            entity.HasKey(s => s.Id);
            entity.Property(s => s.Name).IsRequired().HasMaxLength(200);
            entity.Property(s => s.ContentType).IsRequired().HasMaxLength(100);
            entity.Property(s => s.ImageData).IsRequired();
        });

        modelBuilder.Entity<FidsSetting>(entity =>
        {
            entity.ToTable("FidsSetting");
            entity.HasKey(s => s.Key);
            entity.Property(s => s.Key).HasMaxLength(100);
            entity.Property(s => s.Value).IsRequired();
        });

        base.OnModelCreating(modelBuilder);
    }
}
