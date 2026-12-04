using Aero.Flight.Domain.Audit.Ops;
using Aero.Shared.Infrastructure.Persistence.Configuration;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aero.Flight.Infrastructure.Persistence.Configurations.Audits.Flights;

internal sealed class DepartureFlightAuditConfiguration : BaseAuditConfiguration<DepartureFlightAudit>
{
    // The flight audit screen reads a flight's history by its primary key.
    protected override void ConfigureAudit(EntityTypeBuilder<DepartureFlightAudit> builder) =>
        builder.HasIndex(a => a.PrimaryKey);
}
