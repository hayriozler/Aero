using Aero.TextMessageParser.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using static Aero.TextMessageParser.Api.Tests.Infrastructure.MessagePipeline;
using static Aero.TextMessageParser.Api.Tests.Infrastructure.SampleMessages;

namespace Aero.TextMessageParser.Api.Tests.Processing;

public class ParsedMessageTests
{
    [Fact(DisplayName = "Bug 14: a BSM with .V .F .N .P is stored as one event with its tag, flight and passenger name")]
    [Trait("Bug", "14")]
    public async Task Parsed_message_carries_the_parsed_values()
    {
        using var db = TestDbContextFactory.Create();
        await SendAsync(db, BsmText(V, F, N1, P));

        var ev = await db.DepartureBaggageEvents.SingleAsync(TestContext.Current.CancellationToken);
        Check.Equal("0220123456", ev.TagNumber, "Bag tag.");
        Check.Equal("LH", ev.AirlineCode, "Airline code.");
        Check.Equal("400", ev.FlightNumber, "Flight number.");
        Check.Equal("JOHN DOE", ev.ReadData().Passenger?.Name, "Passenger name.");
        Check.True(!ev.IsConsumed && ev.Applied, "A new event is applied and not consumed.");
    }

    [Fact(DisplayName = "Bug 14: a BSM without .S and .P must not store the default char or empty strings (PostgreSQL rejects a NUL character)")]
    [Trait("Bug", "14")]
    public async Task Missing_passenger_elements_become_null()
    {
        using var db = TestDbContextFactory.Create();
        await SendAsync(db, BsmText(V, F, N1));

        var data = (await db.DepartureBaggageEvents.SingleAsync(TestContext.Current.CancellationToken)).ReadData();
        Check.True(data.Passenger is null, "Without .S and .P there is no passenger, not a passenger with '\\0' and empty strings.");
    }

    [Fact(DisplayName = "Bug 14: MarkConsumed sets the flag and the time")]
    [Trait("Bug", "14")]
    public async Task Mark_consumed_sets_flag()
    {
        using var db = TestDbContextFactory.Create();
        await SendAsync(db, BsmText(V, F, N1));
        var ev = await db.DepartureBaggageEvents.SingleAsync(TestContext.Current.CancellationToken);
        var at = new DateTime(2026, 11, 8, 12, 0, 0, DateTimeKind.Utc);

        ev.MarkConsumed(at);

        Check.True(ev.IsConsumed, "Consumed flag.");
        Check.True(ev.ConsumedAt == at, "Consumed time.");
    }
}
