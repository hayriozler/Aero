using System.Text.Json;
using System.Text.Json.Serialization;

namespace Aero.Fids.Domain.Flights;

/// <summary>
/// What a screen says about a flight. <c>Code</c> names the message and screens look the text up by it,
/// <c>Tone</c> is the emphasis (<see cref="RemarkTone"/>), and <c>Time</c> fills the {time} placeholder of messages that show one.
/// </summary>
/// <summary>How strongly a remark is emphasised. Sent as "ok", "info", "warn", "alert", "muted"; designs style by that name.</summary>
[JsonConverter(typeof(RemarkToneConverter))]
public enum RemarkTone { Ok, Info, Warn, Alert, Muted }

public sealed class RemarkToneConverter() : JsonStringEnumConverter<RemarkTone>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

public sealed record FlightRemark(string Code, RemarkTone Tone, string? Time = null);


public static class RemarkCodes
{
    public const string Cancelled = "CANCELLED";
    public const string Diverted = "DIVERTED";
    public const string Departed = "DEPARTED";
    public const string Boarding = "BOARDING";
    public const string Landed = "LANDED";
    public const string Delayed = "DELAYED";
    public const string Expected = "EXPECTED";
    public const string Scheduled = "SCHEDULED";
    public const string GoToGate = "GO_TO_GATE";
    public const string GateOpen = "GATE_OPEN";
    public const string CheckInOpen = "CHECKIN_OPEN";
    public const string BaggageOnBelt = "BAGGAGE_ON_BELT";
    public const string BeltOpen = "BELT_OPEN";
    public const string BeltClosed = "BELT_CLOSED";
}

/// <summary>
/// The one place that decides which remark a flight gets on a flight list, a gate screen or a belt screen.
/// Screen designs only turn the code into text, so every design shows the same thing and the rules can be tested.
/// </summary>
public static class FlightRemarks
{
    private const string _arrival = "Arrival";

    /// <summary>Remark column of a departure or arrival list. Null when there is nothing to say.</summary>
    public static FlightRemark? ForList(FidsFlight f)
    {
        if (f.FlightType == _arrival)
        {
            switch (f.Status)
            {
                case InternalFlightStatuses.Cancelled: return new(RemarkCodes.Cancelled, RemarkTone.Alert);
                case InternalFlightStatuses.Diverted: return new(RemarkCodes.Diverted, RemarkTone.Alert);
                case InternalFlightStatuses.Landed:
                case InternalFlightStatuses.Completed:
                    return IsOpen(f, ResourceKinds.Belt)
                        ? new(RemarkCodes.BaggageOnBelt, RemarkTone.Ok)
                        : new(RemarkCodes.Landed, RemarkTone.Ok, f.EstimatedTimeLocal);
            }
            return IsLate(f) ? new(RemarkCodes.Expected, RemarkTone.Info, f.EstimatedTimeLocal) : null;
        }

        switch (f.Status)
        {
            case InternalFlightStatuses.Cancelled: return new(RemarkCodes.Cancelled, RemarkTone.Alert);
            case InternalFlightStatuses.Diverted: return new(RemarkCodes.Diverted, RemarkTone.Alert);
            case InternalFlightStatuses.Departed:
            case InternalFlightStatuses.Completed: return new(RemarkCodes.Departed, RemarkTone.Muted);
            case InternalFlightStatuses.Boarding: return new(RemarkCodes.Boarding, RemarkTone.Ok);
        }
        if (IsLate(f)) return new(RemarkCodes.Delayed, RemarkTone.Alert, f.EstimatedTimeLocal);
        if (IsOpen(f, ResourceKinds.Gate)) return new(RemarkCodes.GoToGate, RemarkTone.Warn);
        if (IsOpen(f, ResourceKinds.Counter)) return new(RemarkCodes.CheckInOpen, RemarkTone.Info);
        return null;
    }

    /// <summary>Status line of a gate screen, for a flight at a gate whose own status is <paramref name="gateStatus"/>.</summary>
    public static FlightRemark ForGate(FidsFlight f, string? gateStatus)
    {
        switch (f.Status)
        {
            case InternalFlightStatuses.Cancelled: return new(RemarkCodes.Cancelled, RemarkTone.Alert);
            case InternalFlightStatuses.Boarding: return new(RemarkCodes.Boarding, RemarkTone.Ok);
            case InternalFlightStatuses.Departed:
            case InternalFlightStatuses.Completed: return new(RemarkCodes.Departed, RemarkTone.Muted);
        }
        if (IsLate(f)) return new(RemarkCodes.Delayed, RemarkTone.Alert, f.EstimatedTimeLocal);
        if (gateStatus == InternalResourceStatuses.Open) return new(RemarkCodes.GateOpen, RemarkTone.Warn);
        return new(RemarkCodes.Scheduled, RemarkTone.Info);
    }

    /// <summary>Status line of a baggage belt screen, for a flight on a belt whose own status is <paramref name="beltStatus"/>.</summary>
    public static FlightRemark ForBelt(FidsFlight f, string? beltStatus)
    {
        var arrival = f.FlightType == _arrival;
        switch (f.Status)
        {
            case InternalFlightStatuses.Cancelled: return new(RemarkCodes.Cancelled, RemarkTone.Alert);
            case InternalFlightStatuses.Departed: return new(RemarkCodes.Departed, RemarkTone.Muted);
            case InternalFlightStatuses.Completed when !arrival: return new(RemarkCodes.Departed, RemarkTone.Muted);
        }
        if (beltStatus == InternalResourceStatuses.Open)
            return new(arrival ? RemarkCodes.BaggageOnBelt : RemarkCodes.BeltOpen, RemarkTone.Ok);
        if (beltStatus == InternalResourceStatuses.Closed) return new(RemarkCodes.BeltClosed, RemarkTone.Muted);
        if (arrival && f.Status is InternalFlightStatuses.Landed or InternalFlightStatuses.Completed) return new(RemarkCodes.Landed, RemarkTone.Info);
        if (IsLate(f)) return new(RemarkCodes.Expected, RemarkTone.Warn, f.EstimatedTimeLocal);
        return new(RemarkCodes.Expected, RemarkTone.Info, f.EstimatedTimeLocal ?? f.ScheduledTimeLocal);
    }

    // Late means the estimate is after the schedule and reads differently on the clock.
    public static bool IsLate(FidsFlight f) =>
        !string.IsNullOrEmpty(f.EstimatedTimeLocal) && f.EstimatedTime > f.ScheduledTime && f.EstimatedTimeLocal != f.ScheduledTimeLocal;

    private static bool IsOpen(FidsFlight f, string kind) =>
        f.Resources.Any(r => r.Kind == kind && r.Status == InternalResourceStatuses.Open);
}
