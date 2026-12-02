using Aero.Shared.Infrastructure.Extensions;
using Aero.Shared.Infrastructure.Persistence.Configuration;
using Aero.Shared.Domain.Identity.Audits;
using Aero.Shared.Domain;
using Aero.Flight.Domain.Configuration;
using Aero.Flight.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aero.Flight.Infrastructure.Persistence.Configurations.AeroConfigurations;

internal sealed class AeroConfigurationConfiguration : IEntityTypeConfiguration<AeroConfiguration>
{
    public void Configure(EntityTypeBuilder<AeroConfiguration> builder)
    {
        builder.ToTable("AeroConfiguration", "ops");
        builder.HasKey(a => a.Id);
        AuditConfiguration.Apply<AeroConfiguration, int>(builder);

        builder.Property(a => a.ConfigurationName).IsRequired().HasMaxLength(100);
        builder.Property(a => a.Value).HasMaxLength(500);
        builder.Property(a => a.ConfigType).HasMaxLength(20);
        builder.Property(a => a.Description).HasMaxLength(500);

        builder.HasAuditType<AeroConfiguration, AeroConfigurationAudit>();
    }
}
