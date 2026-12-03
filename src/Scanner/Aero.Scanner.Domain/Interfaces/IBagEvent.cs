namespace Aero.Scanner.Domain.Interfaces;

public interface IBagEvent
{
    long BagId { get; }
    long? MessageId { get; }
    int? DeviceId { get; }
    string? UserName { get; }
    string EventId { get; }
    string? Description { get; }
    DateTime EventTime { get; }
}
