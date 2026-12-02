namespace Aero.TextMessageParser.Contracts.Responses;

public sealed record ParsedPassengerResponse(
    char? Status,
    string? Name,
    string? SequenceNumber,
    string? SecurityNumber,
    char? Class,
    char? ProfileStatus,
    string? SeatNumber);
