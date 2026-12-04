using Aero.Shared.Domain;

namespace Aero.Flight.Domain.Audit.Ops.Resources;

public sealed record OpsFlightParkPositionAudit : AuditLogBase, IFlightResourceAudit
{
    public long? FlightId { get; set; }
    public string? ResourceCode { get; set; }
}
