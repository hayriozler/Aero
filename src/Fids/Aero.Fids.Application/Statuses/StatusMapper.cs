using Aero.Fids.Domain.Flights;

namespace Aero.Fids.Application.Statuses;

public sealed class StatusMapper
{
    private readonly IReadOnlyDictionary<string, string> _flightDefaults;
    private readonly IReadOnlyDictionary<(string FlightType, string External), string> _flightTyped;
    private readonly IReadOnlyDictionary<(string Dimension, string? FlightType, string External), string> _resource;

    private StatusMapper(
        IReadOnlyDictionary<string, string> flightDefaults,
        IReadOnlyDictionary<(string, string), string> flightTyped,
        IReadOnlyDictionary<(string, string?, string), string> resource)
    {
        _flightDefaults = flightDefaults;
        _flightTyped = flightTyped;
        _resource = resource;
    }

    public static StatusMapper Build(IEnumerable<StatusMapping> mappings)
    {
        var flightDefaults = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var flightTyped = new Dictionary<(string, string), string>();
        var resource = new Dictionary<(string, string?, string), string>();

        foreach (var mapping in mappings)
        {
            var externalKey = mapping.ExternalValue.ToUpperInvariant();

            if (mapping.Dimension == StatusMappingDimensions.Flight)
            {
                if (mapping.FlightType is null)
                    flightDefaults[externalKey] = mapping.InternalValue;
                else
                    flightTyped[(mapping.FlightType, externalKey)] = mapping.InternalValue;
            }
            else
            {
                resource[(mapping.Dimension, mapping.FlightType, externalKey)] = mapping.InternalValue;
            }
        }

        return new StatusMapper(flightDefaults, flightTyped, resource);
    }

    public string MapFlightStatus(string? externalValue, string flightType)
    {
        if (string.IsNullOrWhiteSpace(externalValue))
            return InternalFlightStatuses.Unknown;

        var key = externalValue.ToUpperInvariant();
        if (_flightTyped.TryGetValue((flightType, key), out var typed))
            return typed;

        return _flightDefaults.GetValueOrDefault(key, InternalFlightStatuses.Unknown);
    }

    // dimension is one of StatusMappingDimensions.Gate/Belt/Counter/Spot. Arrival and departure belts have different
    // statuses, so a mapping can be set for one flight type; one without a flight type applies to both.
    public string MapResourceStatus(string? externalValue, string dimension, string? flightType = null)
    {
        if (string.IsNullOrWhiteSpace(externalValue))
            return InternalResourceStatuses.Unknown;

        var key = externalValue.ToUpperInvariant();
        if (flightType is not null && _resource.TryGetValue((dimension, flightType, key), out var typed))
            return typed;

        return _resource.GetValueOrDefault((dimension, null, key), InternalResourceStatuses.Unknown);
    }
}
