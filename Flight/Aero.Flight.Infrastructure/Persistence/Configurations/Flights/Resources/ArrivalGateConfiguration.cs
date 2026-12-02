using Aero.Shared.Infrastructure.Extensions;
using Aero.Flight.Domain.Audit.Ops.Resources;
using Aero.Flight.Domain.Metadatas;
using Aero.Flight.Domain.Ops.Resources;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aero.Flight.Infrastructure.Persistence.Configurations.Flights.Resources;

internal sealed class ArrivalGateConfiguration : IEntityTypeConfiguration<OpsArrivalGate>
{
    public void Configure(EntityTypeBuilder<OpsArrivalGate> builder)
    {
        builder.ToTable("ArrivalGate", "ops");
        builder.Property(g => g.Id).UseSequence("FlightResourceSequence");
        builder.HasIndex(g => new { g.Code, g.BeginPlan, g.EndPlan });
        builder.HasOne<GateStatus>().WithMany().HasForeignKey(g => g.StatusCode);
        builder.HasAuditType<OpsArrivalGate, OpsArrivalGateAudit>();
    }
}
