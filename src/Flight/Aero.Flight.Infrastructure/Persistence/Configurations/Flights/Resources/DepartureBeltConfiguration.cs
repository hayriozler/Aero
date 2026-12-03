using Aero.Flight.Domain.Audit.Ops.Resources;
using Aero.Flight.Domain.Metadatas;
using Aero.Flight.Domain.Ops.Resources;
using Aero.Shared.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aero.Flight.Infrastructure.Persistence.Configurations.Flights.Resources;

internal sealed class DepartureBeltConfiguration : IEntityTypeConfiguration<OpsDepartureBelt>
{
    public void Configure(EntityTypeBuilder<OpsDepartureBelt> builder)
    {
        builder.ToTable("DepartureBelt", "ops");
        builder.Property(b => b.Id).UseSequence("FlightResourceSequence");
        builder.HasIndex(b => new { b.Code, b.BeginPlan, b.EndPlan });
        builder.HasOne<DepartureBeltStatus>().WithMany().HasForeignKey(b => b.StatusCode);
        builder.HasAuditType<OpsDepartureBelt, OpsDepartureBeltAudit>();
    }
}
