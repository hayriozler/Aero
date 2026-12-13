using Aero.TextMessageParser.Application.Dtos;
using Aero.TextMessageParser.Domain;

namespace Aero.TextMessageParser.Application.Services;

/// <summary>The per-bag block of a BPM event, from the entry BpmGroups made for the bag. Null when it names no bag.</summary>
internal static class EventTagData
{
    public static EventTag? Of(DepartureBagDto d)
    {
        if (d.BagTags.Count == 0)
            return null;

        var unit = d.LoadUnits?.LastOrDefault();
        return new EventTag(NullIfEmpty(unit?.StowageDeviceId), NullIfEmpty(unit?.Compartment),
            NullIfEmpty(d.LoadSequenceNumbers?.LastOrDefault()), NullIfEmpty(d.Irregularities?.LastOrDefault()?.StatusCode),
            [.. (d.Screening ?? []).Select(x => new EventScreening(NullIfEmpty(x.Instruction), NullIfEmpty(x.Result), NullIfEmpty(x.Reason),
                NullIfEmpty(x.Method), NullIfEmpty(x.Autograph), NullIfEmpty(x.FreeText)))]);
    }

    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
}
