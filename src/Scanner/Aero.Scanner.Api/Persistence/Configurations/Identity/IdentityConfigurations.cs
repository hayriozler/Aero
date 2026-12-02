using Aero.Scanner.Domain.Aggregates.Users;
using Aero.Shared.Domain;
using Aero.Shared.Domain.Identity;
using Aero.Shared.Domain.Identity.Audits;
using Aero.Shared.Infrastructure.Extensions;
using Aero.Shared.Infrastructure.Persistence.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aero.Scanner.Api.Persistence.Configurations.Identity;

// The Shared identity model, mapped for the Scanner database (same shape as Flight and Fids).

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("User", "identity");
        builder.HasKey(u => u.Id);

        builder.Property(u => u.Username).IsRequired().HasMaxLength(100).HasColumnType("citext");
        builder.Property(u => u.PasswordHash).IsRequired().HasMaxLength(500);
        builder.Property(u => u.RealName).HasMaxLength(200);

        builder.HasMany(u => u.Roles).WithOne(ur => ur.User).HasForeignKey(ur => ur.UserId);

        builder.HasIndex(u => u.Username).IsUnique();

        builder.HasAuditType<User, UserAudit>();
        AuditConfiguration.Apply<User, int>(builder);
        builder.IgnoreAudit(u => u.PasswordHash);
    }
}

internal sealed class RoleConfiguration : IEntityTypeConfiguration<Role>
{
    public void Configure(EntityTypeBuilder<Role> builder)
    {
        builder.ToTable("Role", "identity");
        builder.HasKey(r => r.Id);
        AuditConfiguration.Apply<Role, string>(builder);

        builder.Property(r => r.Id).HasColumnName("Name").HasMaxLength(50);
        builder.Property(r => r.Description).HasMaxLength(200);

        builder.HasMany(r => r.UserRoles).WithOne(ur => ur.Role).HasForeignKey(ur => ur.RoleName);

        builder.HasAuditType<Role, RoleAudit>();
    }
}

internal sealed class UserRoleConfiguration : IEntityTypeConfiguration<UserRole>
{
    public void Configure(EntityTypeBuilder<UserRole> builder)
    {
        builder.ToTable("UserRole", "identity");
        builder.HasKey(ur => new { ur.UserId, ur.RoleName });
        builder.Property(ur => ur.UserId).IsRequired();
        builder.Property(ur => ur.RoleName).HasMaxLength(50);

        builder.HasAuditType<UserRole, UserRoleAudit>();
        builder.Property(ur => ur.CreatedBy).IsRequired().HasMaxLength(100);
        builder.Property(ur => ur.UpdatedBy).HasMaxLength(100);
    }
}

internal sealed class PermissionConfiguration : IEntityTypeConfiguration<Permission>
{
    public void Configure(EntityTypeBuilder<Permission> builder)
    {
        builder.ToTable("Permission", "identity");
        builder.HasKey(p => p.Code);
        builder.Property(p => p.Code).HasMaxLength(50);
        builder.Property(p => p.Description).HasMaxLength(200);
    }
}

internal sealed class RolePermissionConfiguration : IEntityTypeConfiguration<RolePermission>
{
    public void Configure(EntityTypeBuilder<RolePermission> builder)
    {
        builder.ToTable("RolePermission", "identity");
        builder.HasKey(rp => new { rp.RoleName, rp.PermissionCode });
        builder.Property(rp => rp.RoleName).HasMaxLength(50);
        builder.Property(rp => rp.PermissionCode).HasMaxLength(50);

        builder.HasOne<Role>().WithMany().HasForeignKey(rp => rp.RoleName);
        builder.HasOne<Permission>().WithMany().HasForeignKey(rp => rp.PermissionCode);
    }
}

internal sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        builder.ToTable("RefreshToken", "identity");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).UseIdentityByDefaultColumn().ValueGeneratedOnAdd();

        builder.Property(t => t.TokenHash).HasMaxLength(128).IsRequired();
        builder.Property(t => t.ExpiresAt).IsRequired();
        builder.Property(t => t.CreatedAt).IsRequired();
        builder.Property(t => t.RevokedAt);

        builder.HasIndex(t => t.TokenHash).IsUnique();
        builder.HasIndex(t => t.UserId);

        builder.HasOne(t => t.User)
            .WithMany(u => u.RefreshTokens)
            .HasForeignKey(t => t.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class AeroConfigurationConfiguration : IEntityTypeConfiguration<AeroConfiguration>
{
    public void Configure(EntityTypeBuilder<AeroConfiguration> builder)
    {
        builder.ToTable("AeroConfiguration", "identity");
        builder.HasKey(a => a.Id);
        AuditConfiguration.Apply<AeroConfiguration, int>(builder);

        builder.Property(a => a.ConfigurationName).IsRequired().HasMaxLength(100);
        builder.Property(a => a.Value).HasMaxLength(500);
        builder.Property(a => a.ConfigType).HasMaxLength(20);
        builder.Property(a => a.Description).HasMaxLength(500);

        builder.HasAuditType<AeroConfiguration, AeroConfigurationAudit>();
    }
}

internal sealed class UserRoleAuditConfiguration : BaseAuditConfiguration<UserRoleAudit> { }

internal sealed class AeroConfigurationAuditConfiguration : BaseAuditConfiguration<AeroConfigurationAudit> { }

// Scanner-owned: links a Shared User to a company.
internal sealed class ScannerUserProfileConfiguration : IEntityTypeConfiguration<ScannerUserProfile>
{
    public void Configure(EntityTypeBuilder<ScannerUserProfile> builder)
    {
        builder.ToTable("UserProfiles", "references");
        builder.HasKey(p => p.UserId);
        builder.Property(p => p.UserId).ValueGeneratedNever();

        builder.Property(p => p.CompanyCode).HasMaxLength(20).HasColumnType("citext").IsRequired();
        builder.Property(p => p.DisplayName).HasMaxLength(100).IsRequired();

        builder.Property(p => p.CreatedAt).IsRequired();
        builder.Property(p => p.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(p => p.UpdatedAt).IsRequired();
        builder.Property(p => p.UpdatedBy).HasMaxLength(100).IsRequired();

        builder.HasOne<User>()
            .WithOne()
            .HasForeignKey<ScannerUserProfile>(p => p.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(p => p.Company)
            .WithMany()
            .HasForeignKey(p => p.CompanyCode)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(p => p.CompanyCode);
    }
}
