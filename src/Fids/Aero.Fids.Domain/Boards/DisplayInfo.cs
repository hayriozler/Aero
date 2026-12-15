namespace Aero.Fids.Domain.Boards;

// Sent to a screen when it connects, so it knows how to lay itself out: its type, its resource,
// where it sits in a bank of screens, the airport's time zone (IANA id) and current UTC offset for the clock, and its terminal.
// DesignUrl is the page of the screen design it should be showing; the SDK opens it if the screen is on another one.
public sealed record DisplayInfo(
    string Name,
    string Type,
    string? ResourceCode,
    string? Location,
    string? BankName,
    int? BankPosition,
    int BankSize,
    string TimeZone,
    int UtcOffsetMinutes,
    string? TerminalCode,
    string? TerminalName,
    string? DesignUrl = null,
    IReadOnlyDictionary<string, string>? RemarkColors = null,
    IReadOnlyDictionary<string, string>? Texts = null,
    string? Language = null,
    bool RightToLeft = false,
    int RouteRotationSeconds = Settings.RouteRotation.DefaultSeconds);
