using Aero.Flight.Domain.Audit.MetaData;
using Aero.Flight.Domain.Metadatas;
using Aero.Shared.Infrastructure.Extensions;
using Aero.Shared.Infrastructure.Persistence.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aero.Flight.Infrastructure.Persistence.Configurations.Metadata;

internal sealed class CheckinClassConfiguration : IEntityTypeConfiguration<CheckinClass>
{
    public void Configure(EntityTypeBuilder<CheckinClass> builder)
    {
        builder.ToTable("CheckinClass", "metadata");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).IsRequired().HasMaxLength(10).HasColumnType("citext").HasColumnName("Code");
        builder.Property(c => c.Description).IsRequired().HasMaxLength(50);

        AuditConfiguration.Apply<CheckinClass, string>(builder);
        builder.HasAuditType<CheckinClass, CheckinClassAudit>();
    }
}
