namespace Aero.Fids.Domain.Boards;

// Sent to a screen when it connects, so it knows how to lay itself out: its type, its resource,
// where it sits in a bank of screens, the airport's current UTC offset for the clock, and its terminal.
public sealed record DisplayInfo(
    string Name,
    string Type,
    string? ResourceCode,
    string? Location,
    string? BankName,
    int? BankPosition,
    int BankSize,
    int UtcOffsetMinutes,
    string? TerminalCode,
    string? TerminalName);
