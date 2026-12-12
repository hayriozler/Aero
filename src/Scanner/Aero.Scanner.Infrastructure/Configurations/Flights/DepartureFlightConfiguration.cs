using Aero.Scanner.Domain.Aggregates.Flights;
using Aero.Scanner.Domain.Audits;
using Aero.Shared.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
namespace Aero.Scanner.Infrastructure.Configurations.Flights;

internal sealed class DepartureFlightConfiguration : IEntityTypeConfiguration<DepartureFlight>
{
    public void Configure(EntityTypeBuilder<DepartureFlight> builder)
    {
        builder.ToTable("DepartureFlights", "ops");
        builder.HasKey(f => f.Id);
        builder.Property(f => f.Id).UseIdentityColumn();
        builder.Property(f => f.RemoteSystemId).HasMaxLength(25).HasColumnType("citext").IsRequired();
        builder.Property(f => f.AirlineCode).HasMaxLength(6).HasColumnType("citext").IsRequired();
        builder.Property(f => f.FlightNumber).HasMaxLength(5).HasColumnType("citext").IsRequired();
        builder.Property(f => f.FlightIataDate).HasMaxLength(5).HasColumnType("citext").IsRequired();
        builder.Property(f => f.ScheduledDateTime).IsRequired();
        builder.Property(f => f.FlightLocalDate);
        builder.Property(f => f.EstimatedDateTime);
        builder.Property(f => f.NextAirport).HasMaxLength(3).IsRequired();
        builder.Property(f => f.DestinationAirport).HasMaxLength(3).IsRequired();
        builder.Property(f => f.CountryType).HasMaxLength(10);
        builder.Property(f => f.Terminal).HasMaxLength(10);
        builder.Property(f => f.Gate).HasMaxLength(10);
        builder.Property(f => f.GateStatus).HasMaxLength(10);
        builder.Property(f => f.CheckIn).HasMaxLength(10);
        builder.Property(f => f.CheckInStatus).HasMaxLength(10);
        builder.Property(f => f.Chute).HasMaxLength(30);
        builder.Property(f => f.BaggageState).HasMaxLength(10);
        builder.Property(f => f.FlightStatus).HasConversion<short>().IsRequired();

        builder.HasOne(f => f.HandlingCompany)
            .WithMany()
            .HasForeignKey(f => f.HandlingCompanyCode)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasMany(f => f.ReconciliationRecords)
            .WithOne()
            .HasForeignKey(l => l.FlightId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasAuditType<DepartureFlight, DepartureFlightLog>();

        builder.HasIndex(f => f.RemoteSystemId).IsUnique();
        builder.HasIndex(f => new { f.ScheduledDateTime, f.HandlingCompanyCode, f.FlightStatus });
        builder.HasIndex(f => new { f.AirlineCode, f.FlightNumber, f.FlightIataDate });
        builder.HasIndex(f => new { f.AirlineCode, f.FlightNumber, f.FlightLocalDate });
        builder.HasIndex(f => f.HandlingCompanyCode);

        builder.IgnoreAudit(p => p.Destination);
        builder.Ignore(p => p.Destination);

        builder.Navigation(n => n.ReconciliationRecords).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
