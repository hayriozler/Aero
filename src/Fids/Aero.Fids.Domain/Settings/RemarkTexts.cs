using Aero.Fids.Domain.Flights;

namespace Aero.Fids.Domain.Settings;

/// <summary>The wording of each remark code on the screens. Admins change it in Settings; these are the defaults. {time} is the remark's time.</summary>
public static class RemarkTexts
{
    public const int MaxLength = 60;

    public static readonly IReadOnlyDictionary<string, string> Defaults = new Dictionary<string, string>
    {
        [RemarkCodes.Cancelled] = "Cancelled",
        [RemarkCodes.Diverted] = "Diverted",
        [RemarkCodes.Departed] = "Departed",
        [RemarkCodes.Boarding] = "Boarding",
        [RemarkCodes.Landed] = "Landed {time}",
        [RemarkCodes.Delayed] = "Delayed {time}",
        [RemarkCodes.Expected] = "Expected {time}",
        [RemarkCodes.Scheduled] = "Scheduled",
        [RemarkCodes.GoToGate] = "Go to gate",
        [RemarkCodes.GateOpen] = "Gate open",
        [RemarkCodes.CheckInOpen] = "Check-in open",
        [RemarkCodes.BaggageOnBelt] = "Baggage on the belt",
        [RemarkCodes.BeltOpen] = "Belt open",
        [RemarkCodes.BeltClosed] = "Belt closed",
    };

    public static bool IsValid(string? text) => !string.IsNullOrWhiteSpace(text) && text.Trim().Length <= MaxLength;
}
