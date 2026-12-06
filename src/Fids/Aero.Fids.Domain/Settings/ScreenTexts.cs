using Aero.Fids.Domain.Flights;

namespace Aero.Fids.Domain.Settings;

/// <summary>One piece of wording on the screens. <see cref="Optional"/> texts may be left empty, which hides them.</summary>
public sealed record ScreenText(string Group, string Key, string Default, bool Optional = false);

/// <summary>
/// Every word the standard screens show, with its default. Admins change them in Settings, screens receive the merged set in
/// <c>displayInfo.texts</c> and look each one up by key. {time}, {flight} and {place} stand for values the screen fills in.
/// </summary>
public static class ScreenTexts
{
    public const int MaxLength = 200;

    public const string Remarks = "Remarks";
    public const string Headings = "Headings";
    public const string FlightLists = "Departure and arrival lists";
    public const string CheckIn = "Check-in desks";
    public const string Gates = "Gates";
    public const string Belts = "Baggage belts";

    public static readonly IReadOnlyList<ScreenText> All =
    [
        new(Remarks, RemarkCodes.Cancelled, "Cancelled"),
        new(Remarks, RemarkCodes.Diverted, "Diverted"),
        new(Remarks, RemarkCodes.Departed, "Departed"),
        new(Remarks, RemarkCodes.Boarding, "Boarding"),
        new(Remarks, RemarkCodes.Landed, "Landed {time}"),
        new(Remarks, RemarkCodes.Delayed, "Delayed {time}"),
        new(Remarks, RemarkCodes.Expected, "Expected {time}"),
        new(Remarks, RemarkCodes.Scheduled, "Scheduled"),
        new(Remarks, RemarkCodes.GoToGate, "Go to gate"),
        new(Remarks, RemarkCodes.GateOpen, "Gate open"),
        new(Remarks, RemarkCodes.CheckInOpen, "Check-in open"),
        new(Remarks, RemarkCodes.BaggageOnBelt, "Baggage on the belt"),
        new(Remarks, RemarkCodes.BeltOpen, "Belt open"),
        new(Remarks, RemarkCodes.BeltClosed, "Belt closed"),

        new(Headings, "TITLE_DEPARTURES", "Departures"),
        new(Headings, "TITLE_ARRIVALS", "Arrivals"),
        new(Headings, "TITLE_CHECKIN", "Check-in"),
        new(Headings, "TITLE_GATE", "Gate"),
        new(Headings, "TITLE_BELT_ARRIVAL", "Baggage reclaim"),
        new(Headings, "TITLE_BELT_DEPARTURE", "Baggage loading"),
        new(Headings, "LABEL_DEPARTURE", "Departure {time}"),
        new(Headings, "LABEL_ARRIVAL", "Arrival {time}"),

        new(FlightLists, "COL_TIME", "Time"),
        new(FlightLists, "COL_DESTINATION", "Destination"),
        new(FlightLists, "COL_ORIGIN", "Origin"),
        new(FlightLists, "COL_FLIGHT", "Flight"),
        new(FlightLists, "COL_CHECKIN", "Check-in"),
        new(FlightLists, "COL_BELT", "Belt"),
        new(FlightLists, "COL_GATE", "Gate"),
        new(FlightLists, "COL_REMARKS", "Remarks"),
        new(FlightLists, "EMPTY_DEPARTURES", "No departures scheduled."),
        new(FlightLists, "EMPTY_ARRIVALS", "No arrivals scheduled."),
        new(FlightLists, "FOOT_DEPARTURES", "Have your passport and boarding pass ready. Check-in closes 60 minutes before departure.", Optional: true),
        new(FlightLists, "FOOT_ARRIVALS", "Welcome. Baggage reclaim and the exit are in the arrival hall.", Optional: true),

        new(CheckIn, "COUNTER_CLOSED", "Desk closed"),
        new(CheckIn, "COUNTER_NEXT_FLIGHT", "Next: {flight} to {place}, departs {time}"),
        new(CheckIn, "COUNTER_SIDE_TITLE", "Security"),
        new(CheckIn, "COUNTER_SIDE_1", "Liquids in hand luggage only in containers of 100 ml or less, packed in one clear plastic bag.", Optional: true),
        new(CheckIn, "COUNTER_SIDE_2", "Power banks and spare batteries go in your hand luggage, never in checked baggage.", Optional: true),
        new(CheckIn, "COUNTER_LATER", "Later at this desk"),
        new(CheckIn, "COUNTER_FOOT", "Please have your passport and booking reference ready.", Optional: true),

        new(Gates, "GATE_NONE", "No departures from this gate"),
        new(Gates, "GATE_SIDE_TITLE", "Boarding"),
        new(Gates, "GATE_SIDE_1", "Boarding starts in groups. Please wait until your group is called.", Optional: true),
        new(Gates, "GATE_SIDE_2", "Have your boarding pass and passport open and ready.", Optional: true),
        new(Gates, "GATE_LATER", "Later from this gate"),
        new(Gates, "GATE_FOOT", "The gate closes 20 minutes before departure.", Optional: true),

        new(Belts, "BELT_NONE_ARRIVAL", "No baggage on this belt"),
        new(Belts, "BELT_NONE_DEPARTURE", "No flights on this belt"),
        new(Belts, "BELT_SIDE_ARRIVAL_1", "Please check your bag tag before you take a bag from the belt.", Optional: true),
        new(Belts, "BELT_SIDE_ARRIVAL_2", "Trolleys are free of charge.", Optional: true),
        new(Belts, "BELT_SIDE_DEPARTURE", "Baggage for the flight shown is being loaded from this belt.", Optional: true),
        new(Belts, "BELT_LATER_ARRIVAL", "Next on this belt"),
        new(Belts, "BELT_LATER_DEPARTURE", "Later on this belt"),
        new(Belts, "BELT_FOOT_ARRIVAL", "Report missing or damaged baggage to the baggage service desk.", Optional: true),
        new(Belts, "BELT_FOOT_DEPARTURE", "Baggage is accepted at check-in only.", Optional: true),
    ];

    public static readonly IReadOnlyDictionary<string, string> Defaults = All.ToDictionary(t => t.Key, t => t.Default);

    private static readonly Dictionary<string, ScreenText> _byKey = All.ToDictionary(t => t.Key);

    public static bool IsKnown(string key) => _byKey.ContainsKey(key);

    /// <summary>A text must have 1 to <see cref="MaxLength"/> characters; an optional one may also be empty.</summary>
    public static bool IsValid(string key, string? text) =>
        _byKey.TryGetValue(key, out var def) && text is not null
        && text.Trim().Length <= MaxLength && (def.Optional || text.Trim().Length > 0);
}
