using Aero.Shared.Infrastructure.Extensions;
using Aero.Shared.Infrastructure.Persistence.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Aero.Flight.Infrastructure.Persistence.Configurations;
using Aero.Flight.Domain.Audit.MetaData;
using Aero.Flight.Domain.Metadatas;

namespace Aero.Flight.Infrastructure.Persistence.Configurations.Metadata;

internal sealed class TerminalConfiguration : IEntityTypeConfiguration<Terminal>
{
    public void Configure(EntityTypeBuilder<Terminal> builder)
    {
        builder.ToTable("Terminal", "metadata");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).IsRequired().HasMaxLength(5).HasColumnType("citext").HasColumnName("Code");
        builder.Property(t => t.Description).HasMaxLength(200);

        AuditConfiguration.Apply<Terminal, string>(builder);
        builder.HasAuditType<Terminal, TerminalAudit>();

    }
}
