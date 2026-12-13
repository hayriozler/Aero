using Aero.Flight.Application.Scheduling;
using Aero.Flight.Domain.Messaging;

namespace Aero.Flight.Tests;

public class OutboxMessageIdTests
{
    [Fact(DisplayName = "An outbox row is published under one id, which another tenant or another time does not share")]
    public void Stable_message_id()
    {
        var time = new DateTimeOffset(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);
        var row = OutboxMessage.Create("x", "key", "type", "{}", time);

        var id = OutboxDispatchJob.MessageIdOf("AYT", row);

        Assert.Equal(id, OutboxDispatchJob.MessageIdOf("AYT", OutboxMessage.Create("x", "key", "type", "{}", time)));
        Assert.NotEqual(id, OutboxDispatchJob.MessageIdOf("IST", row));
        Assert.NotEqual(id, OutboxDispatchJob.MessageIdOf("AYT", OutboxMessage.Create("x", "key", "type", "{}", time.AddSeconds(1))));
    }
}
