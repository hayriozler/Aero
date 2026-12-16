using Aero.Flight.Domain.Audit.Ops;
using Aero.Flight.Domain.Ops;
using Aero.Shared.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aero.Flight.Infrastructure.Persistence.Configurations.Flights;

internal sealed class DepartureFlightConfiguration : IEntityTypeConfiguration<DepartureFlight>
{
    public void Configure(EntityTypeBuilder<DepartureFlight> builder)
    {
        builder.ToTable("DepartureFlight", "ops");

        builder.HasMany(f => f.Passengers).WithOne().HasForeignKey(p => p.FlightId);
        builder.HasMany(f => f.OpsBelts).WithOne().HasForeignKey(b => b.FlightId);
        builder.HasMany(f => f.OpsGates).WithOne().HasForeignKey(g => g.FlightId);
        builder.HasMany(f => f.OpsCounters).WithOne().HasForeignKey(c => c.FlightId);
        builder.Property(f => f.DestinationAirportCode).IsRequired().HasMaxLength(4);
        builder.Property(f => f.NextAirportCode).IsRequired().HasMaxLength(4);
        builder.HasMany(f => f.Services).WithOne().HasForeignKey(s => s.FlightId);
        builder.HasMany(f => f.CodeShares).WithOne().HasForeignKey(c => c.FlightId);
        builder.HasMany(f => f.Delays).WithOne().HasForeignKey(d => d.FlightId);

        builder.Ignore(f => f.FlightDateTime);

        builder.HasAuditType<DepartureFlight, DepartureFlightAudit>();

        builder.Property(f => f.Id).UseSequence("DepartureFlightSequence");
        builder.Property(f => f.FlightDate).IsRequired().HasColumnType("date");
        // For lookups. One flight number per date is a unique index over upper(replace(number)), see the migration UniqueFlightPerDay.
        builder.HasIndex(f => new { f.FlightNumber, f.FlightDate });

        builder.OwnsOne(f => f.LoadInfo, o =>
        {
            o.ToTable("DepartureFlightLoadInfo", "ops");
            o.WithOwner().HasForeignKey("FlightId");
            o.Property(l => l.BaggageWeight).HasPrecision(18, 4);
            o.Property(l => l.BaggageTotal).HasPrecision(18, 4);
            o.Property(l => l.CargoWeight).HasPrecision(18, 4);
            o.Property(l => l.MailWeight).HasPrecision(18, 4);
            o.Property(l => l.TotalWeight).HasPrecision(18, 4);
            o.Property(l => l.EquipmentWeight).HasPrecision(18, 4);
            o.Property(l => l.CabinLuggage).HasPrecision(18, 4);
        });
    }
}
