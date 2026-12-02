using Aero.Shared.Infrastructure.Extensions;
using Aero.Shared.Infrastructure.Persistence.Configuration;
using Aero.Flight.Domain.Audit.MetaData;
using Aero.Flight.Domain.Metadatas;
using Aero.Flight.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aero.Flight.Infrastructure.Persistence.Configurations.Metadata;

internal sealed class CompanyTypeConfiguration : IEntityTypeConfiguration<CompanyType>
{
    public void Configure(EntityTypeBuilder<CompanyType> builder)
    {
        builder.ToTable("CompanyType", "metadata");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).IsRequired().HasMaxLength(20).HasColumnType("citext").HasColumnName("Code");
        builder.Property(c => c.Description).IsRequired().HasMaxLength(50);

        AuditConfiguration.Apply<CompanyType, string>(builder);
        builder.HasAuditType<CompanyType, CompanyTypeAudit>();
    }
}
