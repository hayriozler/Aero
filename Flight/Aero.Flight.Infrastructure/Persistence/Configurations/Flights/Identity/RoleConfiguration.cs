using Aero.Shared.Domain.Identity.Audits;
using Aero.Shared.Infrastructure.Extensions;
using Aero.Shared.Infrastructure.Persistence.Configuration;
using Aero.Shared.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aero.Flight.Infrastructure.Persistence.Configurations.Flights.Identity;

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
