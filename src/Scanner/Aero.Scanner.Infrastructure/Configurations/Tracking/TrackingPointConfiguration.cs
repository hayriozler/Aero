using Aero.Scanner.Domain.Aggregates.Tracking;
using Aero.Scanner.Domain.Audits;
using Aero.Shared.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aero.Scanner.Infrastructure.Configurations.Tracking;

internal sealed class TrackingPointConfiguration : IEntityTypeConfiguration<TrackingPoint>
{
    public void Configure(EntityTypeBuilder<TrackingPoint> builder)
    {
        builder.ToTable("TrackingPoints", "ops");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).UseIdentityColumn();

        builder.Property(p => p.AirportCode).HasMaxLength(3).HasColumnType("citext").IsRequired();
        builder.Property(p => p.TerminalCode).HasMaxLength(10);
        builder.Property(p => p.Code).HasMaxLength(20).HasColumnType("citext").IsRequired();
        builder.Property(p => p.Name).HasMaxLength(100).IsRequired();
        builder.Property(p => p.PointType).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(p => p.Stage753).HasConversion<string>().HasMaxLength(12).IsRequired();
        builder.Property(p => p.Direction).HasConversion<string>().HasMaxLength(10).IsRequired();
        builder.Property(p => p.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(p => p.UpdatedBy).HasMaxLength(100).IsRequired();

        builder.HasIndex(p => new { p.AirportCode, p.Code }).IsUnique();

        builder.HasAuditType<TrackingPoint, TrackingPointLog>();
    }
}

internal sealed class TrackingPointAliasConfiguration : IEntityTypeConfiguration<TrackingPointAlias>
{
    public void Configure(EntityTypeBuilder<TrackingPointAlias> builder)
    {
        builder.ToTable("TrackingPointAliases", "ops");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).UseIdentityColumn();

        // As long as the raw location of an event.
        builder.Property(a => a.Code).HasMaxLength(100).HasColumnType("citext").IsRequired();
        builder.Property(a => a.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(a => a.UpdatedBy).HasMaxLength(100).IsRequired();

        builder.HasOne<TrackingPoint>().WithMany().HasForeignKey(a => a.TrackingPointId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(a => a.Code).IsUnique();

        builder.HasAuditType<TrackingPointAlias, TrackingPointAliasLog>();
    }
}
