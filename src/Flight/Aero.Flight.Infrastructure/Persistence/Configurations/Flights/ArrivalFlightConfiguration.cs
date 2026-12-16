using Aero.Flight.Domain.Audit.Ops;
using Aero.Flight.Domain.Metadatas;
using Aero.Flight.Domain.Ops;
using Aero.Shared.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aero.Flight.Infrastructure.Persistence.Configurations.Flights;

internal sealed class ArrivalFlightConfiguration : IEntityTypeConfiguration<ArrivalFlight>
{
    public void Configure(EntityTypeBuilder<ArrivalFlight> builder)
    {
        builder.ToTable("ArrivalFlight", "ops");

        builder.HasMany(f => f.Passengers).WithOne().HasForeignKey(p => p.FlightId);
        builder.HasMany(f => f.OpsBelts).WithOne().HasForeignKey(b => b.FlightId);
        builder.HasMany(f => f.OpsGates).WithOne().HasForeignKey(g => g.FlightId);
        builder.Property(f => f.OriginAirportCode).IsRequired().HasMaxLength(4);
        builder.Property(f => f.PreviousAirportCode).IsRequired().HasMaxLength(4);
        builder.HasMany(f => f.Services).WithOne().HasForeignKey(s => s.FlightId);
        builder.HasMany(f => f.CodeShares).WithOne().HasForeignKey(c => c.FlightId);
        builder.HasMany(f => f.Delays).WithOne().HasForeignKey(d => d.FlightId);



        builder.HasAuditType<ArrivalFlight, ArrivalFlightAudit>();

        builder.Property(f => f.Id).UseSequence("ArrivalFlightSequence");
        builder.Property(f => f.FlightDate).IsRequired().HasColumnType("date");
        // For lookups. One flight number per date is a unique index over upper(replace(number)), see the migration UniqueFlightPerDay.
        builder.HasIndex(f => new { f.FlightNumber, f.FlightDate });
        builder.Property(f => f.DivertAirportCode).HasMaxLength(3);

        builder.HasOne<Airport>().WithMany().HasForeignKey(f => f.DivertAirportCode);

        builder.OwnsOne(f => f.LoadInfo, o =>
        {
            o.ToTable("ArrivalFlightLoadInfo", "ops");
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
