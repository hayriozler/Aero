using Aero.Scanner.Domain.Aggregates.Mappings;
using Aero.Scanner.Domain.Audits;
using Aero.Shared.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
namespace Aero.Scanner.Infrastructure.Configurations.References;

internal sealed class ArrivalDayOffsetConfiguration : IEntityTypeConfiguration<ArrivalDayOffset>
{
    public void Configure(EntityTypeBuilder<ArrivalDayOffset> builder)
    {
        builder.ToTable("ArrivalDayOffsets", "references");

        builder.HasKey(p => new { p.AirlineCode, p.FlightNumber });

        // The same types as on the arrival flight, so both are matched without regard to case.
        builder.Property(p => p.AirlineCode).HasMaxLength(5).HasColumnType("citext").IsRequired();
        builder.Property(p => p.FlightNumber).HasMaxLength(7).HasColumnType("citext").IsRequired();
        builder.Property(p => p.DaysAfterDeparture).IsRequired();

        builder.Property(p => p.CreatedAt).IsRequired();
        builder.Property(p => p.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(p => p.UpdatedAt).IsRequired();
        builder.Property(p => p.UpdatedBy).HasMaxLength(100).IsRequired();

        builder.HasAuditType<ArrivalDayOffset, ArrivalDayOffsetLog>();
        builder.HasAuditDisplayName(e => e.AirlineCode, "Airline Code");
        builder.HasAuditDisplayName(e => e.FlightNumber, "Flight Number");
        builder.HasAuditDisplayName(e => e.DaysAfterDeparture, "Days After Departure");
    }
}
