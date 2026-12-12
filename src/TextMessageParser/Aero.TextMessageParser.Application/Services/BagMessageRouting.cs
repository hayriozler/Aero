using Aero.TextMessageParser.Application.Dtos;
using Aero.TextMessageParser.Domain;

namespace Aero.TextMessageParser.Application.Services;

/// <summary>Which side of the baggage model a bag message belongs to.</summary>
public enum BagSide
{
    /// <summary>Originating, transfer or onward baggage: <see cref="ParsedDepartureBaggage"/>.</summary>
    Departure,
    /// <summary>Inbound-only (terminating) baggage: <see cref="ParsedArrivalBaggage"/>.</summary>
    Arrival
}

/// <summary>
/// The one place that decides whether a bag message is about a departing (or transferring) bag or an arriving one.
/// </summary>
/// <remarks>
/// A bag is either transfer/onward (the departure side) or inbound-only (the arrival side); there is no other category.
/// <list type="bullet">
/// <item>A message with an .F and/or an .O element is on the <b>departure</b> side (ParsedDepartureBaggages). Its .I elements, if any,
/// are kept as inbound information in the event data.</item>
/// <item>A message with an .I element and neither .F nor .O (terminating baggage, RP1745 4.8) is on the <b>arrival</b> side
/// (ParsedArrivalBaggages, ArrivalBaggageEvents).</item>
/// <item>Anything else (no .I, no .F, no .O, for example a BPM that names only .B) stays on the departure side, as before.</item>
/// <item>A message that names no bag tag (a container move, .U only) is history and always stays on the departure side.</item>
/// </list>
/// BSM, BSM CHG, BSM DEL and BPM can be on the arrival side. A BUM needs .F, so it is always on the departure side. A BCM is about a
/// flight and is not a bag message.
/// </remarks>
public static class BagMessageRouting
{
    public static BagSide SideOf(bool hasOutbound, int onwardCount, int inboundCount) =>
        inboundCount > 0 && !hasOutbound && onwardCount == 0 ? BagSide.Arrival : BagSide.Departure;

    /// <summary>The side of a BSM, BSM CHG or BPM. A message without a bag tag is always departure-side history.</summary>
    public static BagSide SideOf(DepartureBagDto d) =>
        TagsOf(d).Count == 0 ? BagSide.Departure : SideOf(HasFlight(d.AirlineCode, d.FlightNumber), d.Onwards.Count, d.Inbounds?.Count ?? 0);

    /// <summary>The side of a BSM DEL or BUM.</summary>
    public static BagSide SideOf(BagRemovalDto r) =>
        r.BagTags.Count == 0 ? BagSide.Departure : SideOf(HasFlight(r.AirlineCode, r.FlightNumber), r.Onwards?.Count ?? 0, r.Inbounds?.Count ?? 0);

    private static bool HasFlight(string airline, string number) => !string.IsNullOrEmpty(airline) && !string.IsNullOrEmpty(number);

    // The tags of .N plus the tags of .B (a BPM may name a bag only in .B).
    private const int _maxConsecutiveTags = 999;

    public static List<string> TagsOf(DepartureBagDto d)
    {
        var tags = new List<string>(d.BagTags);
        foreach (var b in d.Irregularities ?? [])
            tags.AddRange(TagsOf(b));
        return [.. tags.Distinct()];
    }

    /// <summary>The tags one .B element names: its tag and the consecutive ones.</summary>
    public static IEnumerable<string> TagsOf(BagIrregularityDto b)
    {
        if (b.TagNumber.Length == 10 && int.TryParse(b.TagNumber.AsSpan(4), out var serial))
        {
            var count = int.TryParse(b.ConsecutiveTags, out var c) ? Math.Clamp(c, 1, _maxConsecutiveTags) : 1;
            for (var i = 0; i < count; i++)
                yield return $"{b.TagNumber[..4]}{(serial + i) % Consts.BagTagSerialModulus:D6}";
        }
        else if (b.TagNumber.Length > 0)
            yield return b.TagNumber;
    }
}
