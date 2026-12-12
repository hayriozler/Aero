using Aero.Scanner.Domain.Aggregates.Tracking;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aero.Scanner.Infrastructure.Configurations.Tracking;

internal sealed class BagTrackingEventConfiguration : IEntityTypeConfiguration<BagTrackingEvent>
{
    public void Configure(EntityTypeBuilder<BagTrackingEvent> builder)
    {
        builder.ToTable("BagTrackingEvents", "ops");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).UseIdentityColumn();

        builder.Property(e => e.Source).HasConversion<string>().HasMaxLength(8).IsRequired();
        builder.Property(e => e.SourceKey).HasMaxLength(100).IsRequired();
        builder.Property(e => e.Origin).HasConversion<string>().HasMaxLength(8).IsRequired();
        builder.Property(e => e.TagNumber).HasMaxLength(10).IsRequired();
        builder.Property(e => e.Direction).HasConversion<string>().HasMaxLength(10).IsRequired();
        // The types of the flight columns they are copied from.
        builder.Property(e => e.AirlineCode).HasMaxLength(6).HasColumnType("citext");
        builder.Property(e => e.FlightNumber).HasMaxLength(7).HasColumnType("citext");
        builder.Property(e => e.HandlingCompanyCode).HasMaxLength(20).HasColumnType("citext");
        builder.Property(e => e.StationCode).HasMaxLength(3).HasColumnType("citext").IsRequired();
        builder.Property(e => e.EventType).HasConversion<string>().HasMaxLength(24).IsRequired();
        builder.Property(e => e.ResultCode).HasMaxLength(16);
        builder.Property(e => e.ReasonCode).HasMaxLength(64);
        builder.Property(e => e.RawLocation).HasMaxLength(100);
        builder.Property(e => e.TimeQuality).HasConversion<string>().HasMaxLength(12).IsRequired();
        builder.Property(e => e.UserName).HasMaxLength(20);
        builder.Property(e => e.ContainerCode).HasMaxLength(20);
        builder.Property(e => e.Compartment).HasMaxLength(10);
        builder.Property(e => e.LoadSequence).HasMaxLength(10);

        // No foreign key to bags or flights: the history outlives them.
        builder.HasOne<TrackingPoint>().WithMany().HasForeignKey(e => e.TrackingPointId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(e => e.EventUid).IsUnique();
        builder.HasIndex(e => new { e.Source, e.SourceKey }).IsUnique();
        builder.HasIndex(e => e.TagNumber);
        builder.HasIndex(e => new { e.AirlineCode, e.FlightDate });
        builder.HasIndex(e => new { e.HandlingCompanyCode, e.FlightDate });
    }
}
