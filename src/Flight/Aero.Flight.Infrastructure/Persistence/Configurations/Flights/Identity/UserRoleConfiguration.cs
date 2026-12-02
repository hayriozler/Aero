using Aero.Shared.Domain.Identity.Audits;
using Aero.Shared.Infrastructure.Extensions;
using Aero.Shared.Infrastructure.Persistence.Configuration;
using Aero.Shared.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aero.Flight.Infrastructure.Persistence.Configurations.Flights.Identity;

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
