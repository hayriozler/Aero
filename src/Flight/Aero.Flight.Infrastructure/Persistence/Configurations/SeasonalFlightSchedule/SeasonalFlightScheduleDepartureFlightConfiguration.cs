using Aero.Flight.Domain.SeasonalFlightSchedules;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aero.Flight.Infrastructure.Persistence.Configurations.SeasonalFlightSchedule;

internal sealed class SeasonalFlightScheduleDepartureFlightConfiguration : IEntityTypeConfiguration<SeasonalFlightScheduleDepartureFlight>
{
    public void Configure(EntityTypeBuilder<SeasonalFlightScheduleDepartureFlight> builder)
    {
        builder.ToTable("SeasonalFlightScheduleDepartureFlight", "ops");


        builder.Property(f => f.Id).UseSequence("SeasonalFlightScheduleDepartureFlightSequence");
        builder.Property(f => f.DestinationAirportCode).IsRequired().HasMaxLength(4);
        builder.Property(f => f.NextAirportCode).IsRequired().HasMaxLength(4);
    }
}
