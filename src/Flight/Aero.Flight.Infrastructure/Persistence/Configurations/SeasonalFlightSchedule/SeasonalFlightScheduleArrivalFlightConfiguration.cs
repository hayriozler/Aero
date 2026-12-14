using Aero.Flight.Domain.SeasonalFlightSchedules;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aero.Flight.Infrastructure.Persistence.Configurations.SeasonalFlightSchedule;

internal sealed class SeasonalFlightScheduleArrivalFlightConfiguration : IEntityTypeConfiguration<SeasonalFlightScheduleArrivalFlight>
{
    public void Configure(EntityTypeBuilder<SeasonalFlightScheduleArrivalFlight> builder)
    {
        builder.ToTable("SeasonalFlightScheduleArrivalFlight", "ops");


        builder.Property(f => f.Id).UseSequence("SeasonalFlightScheduleArrivalFlightSequence");
        builder.Property(f => f.OriginAirportCode).IsRequired().HasMaxLength(4);
        builder.Property(f => f.PreviousAirportCode).IsRequired().HasMaxLength(4);
    }
}
