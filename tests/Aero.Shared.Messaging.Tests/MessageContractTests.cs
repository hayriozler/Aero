using Aero.Shared.Contracts.Messaging;

namespace Aero.Shared.Messaging.Tests;

public sealed class MessageContractTests
{
    [Fact]
    public void The_id_of_an_event_is_the_same_in_every_process()
    {
        // A fixed value, computed outside this code (SHA-256 of "AYT\ndeparture\n42"): a change here breaks deduplication.
        Assert.Equal(new Guid("9e3a19ca-9847-8de4-8803-9b73d82d1e03"), MessageIds.For("AYT", MessageStreams.Departure, 42));
        Assert.Equal(MessageIds.For("AYT", MessageStreams.Departure, 42), MessageIds.For("ayt", "Departure", 42));
    }

    [Fact]
    public void Tenant_stream_and_event_each_change_the_id()
    {
        Guid[] ids =
        [
            MessageIds.For("AYT", MessageStreams.Departure, 1),
            MessageIds.For("SAW", MessageStreams.Departure, 1),
            MessageIds.For("AYT", MessageStreams.Arrival, 1),
            MessageIds.For("AYT", MessageStreams.Flight, 1),
            MessageIds.For("AYT", MessageStreams.Departure, 2)
        ];

        Assert.Equal(ids.Length, ids.Distinct().Count());
        Assert.All(ids, id => Assert.Equal(8, id.Version));
    }
}
