using Aero.Shared.Domain.Identity.Audits;
using Aero.Shared.Infrastructure.Extensions;
using Aero.Shared.Infrastructure.Persistence.Configuration;
using Aero.Shared.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aero.Flight.Infrastructure.Persistence.Configurations.Flights.Identity;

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
