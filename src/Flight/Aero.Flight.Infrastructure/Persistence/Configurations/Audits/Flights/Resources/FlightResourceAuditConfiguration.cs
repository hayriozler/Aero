using Aero.Shared.Domain;
using Aero.Shared.Infrastructure.Persistence.Configuration;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aero.Flight.Infrastructure.Persistence.Configurations.Audits.Flights.Resources;

// The flight audit screen reads a resource's history by FlightId.
internal abstract class FlightResourceAuditConfiguration<T> : BaseAuditConfiguration<T>
    where T : AuditLogBase, IFlightResourceAudit
{
    protected override void ConfigureAudit(EntityTypeBuilder<T> builder)
    {
        builder.Property(a => a.ResourceCode).HasMaxLength(20);
        builder.HasIndex(a => a.FlightId);
    }
}
