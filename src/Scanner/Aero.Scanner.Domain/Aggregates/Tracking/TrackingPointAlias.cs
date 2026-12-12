using Aero.Shared.Domain;

namespace Aero.Scanner.Domain.Aggregates.Tracking;

/// <summary>A location code as messages or other systems send it (BPM .J read location, reader id), mapped to a tracking point.</summary>
public sealed class TrackingPointAlias : CompositeEntity
{
    private TrackingPointAlias() { }

    public int Id { get; private set; }
    public int TrackingPointId { get; private set; }
    public string Code { get; private set; } = string.Empty;

    public static TrackingPointAlias Create(int trackingPointId, string code) =>
        new() { TrackingPointId = trackingPointId, Code = code.Trim().ToUpperInvariant() };
}
