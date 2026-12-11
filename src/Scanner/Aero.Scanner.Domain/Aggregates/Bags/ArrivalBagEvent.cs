using Aero.Scanner.Domain.Interfaces;
using Aero.Shared.Domain;

namespace Aero.Scanner.Domain.Aggregates.Bags;

public sealed class ArrivalBagEvent : Entity<long>, IBagEvent
{
    public ArrivalBag ArrivalBag { get; private set; } = null!;

    public long BagId { get; private set; }

    public long? MessageId { get; private set; }

    public int? DeviceId { get; private set; }

    public string? UserName { get; private set; }

    public string EventId { get; private set; } = string.Empty;
    public string? Description { get; private set; }

    public DateTime EventTime { get; private set; }

    private ArrivalBagEvent() { }
    public static ArrivalBagEvent Create(
        ArrivalBag arrivalBag,
        long? messageId,
        string eventId,
        string? description = null,
        int? deviceId = null,
        string? userName = null) => new()
        {
            ArrivalBag = arrivalBag,
            MessageId = messageId,
            EventId = eventId,
            Description = description,
            DeviceId = deviceId,
            UserName = userName,
            EventTime = DateTime.UtcNow
        };
}
