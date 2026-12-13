using Aero.Shared.Domain;

namespace Aero.Scanner.Domain.Aggregates.Tracking;

/// <summary>
/// A place where bags are seen: a check-in desk, a make-up position, a belt. Deactivated, never deleted, because tracking events
/// refer to it.
/// </summary>
public sealed class TrackingPoint : CompositeEntity
{
    private TrackingPoint() { }

    public int Id { get; private set; }
    public string AirportCode { get; private set; } = string.Empty;
    /// <summary>As on the synced flights; null when the point belongs to no terminal.</summary>
    public string? TerminalCode { get; private set; }
    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public TrackingPointType PointType { get; private set; }
    public TrackingStage Stage753 { get; private set; }
    public TrackingDirection Direction { get; private set; }
    public bool RequiresContainer { get; private set; }
    /// <summary>A scan here counts as loaded on the aircraft, for sites that accept a container or cart scan as loading.</summary>
    public bool CountsAsAircraftLoad { get; private set; }
    public bool IsActive { get; private set; } = true;

    public static TrackingPoint Create(string airportCode, string? terminalCode, string code, string name, TrackingPointType pointType,
        TrackingStage stage753, TrackingDirection direction, bool requiresContainer, bool countsAsAircraftLoad)
    {
        var point = new TrackingPoint();
        point.Update(airportCode, terminalCode, code, name, pointType, stage753, direction, requiresContainer, countsAsAircraftLoad);
        return point;
    }

    public void Update(string airportCode, string? terminalCode, string code, string name, TrackingPointType pointType,
        TrackingStage stage753, TrackingDirection direction, bool requiresContainer, bool countsAsAircraftLoad)
    {
        AirportCode = airportCode.Trim().ToUpperInvariant();
        TerminalCode = string.IsNullOrWhiteSpace(terminalCode) ? null : terminalCode.Trim().ToUpperInvariant();
        Code = code.Trim().ToUpperInvariant();
        Name = name.Trim();
        PointType = pointType;
        Stage753 = stage753;
        Direction = direction;
        RequiresContainer = requiresContainer;
        CountsAsAircraftLoad = countsAsAircraftLoad;
    }

    public void SetActive(bool isActive) => IsActive = isActive;
}
