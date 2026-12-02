using Aero.Shared.Infrastructure.Persistence.Configuration;
using Aero.Flight.Domain.Configuration;
using Aero.Flight.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aero.Flight.Infrastructure.Persistence.Configurations.AeroConfigurations;

internal sealed class SystemPropertyConfiguration : IEntityTypeConfiguration<SystemProperty>
{
    public void Configure(EntityTypeBuilder<SystemProperty> builder)
    {
        builder.ToTable("SystemProperty", "ops");
        builder.HasKey(s => s.Id);
        AuditConfiguration.Apply<SystemProperty, string>(builder);

        builder.Property(s => s.Code).IsRequired().HasMaxLength(50);
        builder.Property(s => s.Value).IsRequired().HasMaxLength(500);

        builder.HasIndex(s => s.Code).IsUnique();
    }
}
