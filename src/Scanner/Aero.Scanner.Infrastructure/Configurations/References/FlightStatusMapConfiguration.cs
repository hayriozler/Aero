using Aero.Scanner.Domain.Aggregates.Mappings;
using Aero.Scanner.Domain.Audits;
using Aero.Shared.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
namespace Aero.Scanner.Infrastructure.Configurations.References;

internal sealed class FlightStatusMapConfiguration : IEntityTypeConfiguration<FlightStatusMap>
{
    public void Configure(EntityTypeBuilder<FlightStatusMap> builder)
    {
        builder.ToTable("FlightStatusMaps", "references");

        builder.HasKey(u => new { u.Direction, u.SourceStatus });

        builder.Property(u => u.Direction).HasMaxLength(10).IsRequired();
        builder.Property(u => u.SourceStatus).HasMaxLength(20).IsRequired();
        builder.Property(u => u.TargetStatus).HasMaxLength(20).IsRequired();

        builder.HasAuditType<FlightStatusMap, FlightStatusMapLog>();
        builder.HasAuditDisplayName(e => e.Direction, "Direction");
        builder.HasAuditDisplayName(e => e.SourceStatus, "Flight Status");
        builder.HasAuditDisplayName(e => e.TargetStatus, "Scanner Status");
    }
}
