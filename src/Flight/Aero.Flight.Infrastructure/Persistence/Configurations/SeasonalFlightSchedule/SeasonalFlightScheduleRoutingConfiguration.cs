using Aero.Shared.Infrastructure.Persistence.Configuration;
using Aero.Flight.Domain.SeasonalFlightSchedules;
using Aero.Flight.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aero.Flight.Infrastructure.Persistence.Configurations.SeasonalFlightSchedule;

internal sealed class SeasonalFlightScheduleRoutingConfiguration : IEntityTypeConfiguration<SeasonalFlightScheduleRouting>
{
    public void Configure(EntityTypeBuilder<SeasonalFlightScheduleRouting> builder)
    {
        builder.HasKey(r => r.Id);
        AuditConfiguration.Apply<SeasonalFlightScheduleRouting, int>(builder);

        builder.Property(r => r.SeasonalFlightScheduleFlightId).IsRequired();
        builder.Property(r => r.AirportCode).IsRequired().HasMaxLength(4);
        builder.Property(r => r.LegNumber).IsRequired();
        builder.Property(r => r.DirectionCode).IsRequired().HasMaxLength(3);
    }
}
