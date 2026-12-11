using Aero.TextMessageParser.Api.Tests.Infrastructure;
using Aero.TextMessageParser.Domain;
using Microsoft.EntityFrameworkCore;
using static Aero.TextMessageParser.Api.Tests.Infrastructure.MessagePipeline;
using static Aero.TextMessageParser.Api.Tests.Infrastructure.SampleMessages;

namespace Aero.TextMessageParser.Api.Tests.Processing;

public class ParsedMessageTests
{
    [Fact(DisplayName = "Bug 14: a BSM with .V .F .N .P is stored as a bag with its tag, flight and passenger name, plus one event")]
    [Trait("Bug", "14")]
    public async Task Parsed_message_carries_the_parsed_values()
    {
        using var db = TestDbContextFactory.Create();
        await SendAsync(db, BsmText(V, F, N1, P));

        var bag = await db.ParsedDepartureBaggages.Include(b => b.Passenger).SingleAsync(TestContext.Current.CancellationToken);
        Check.Equal("0220123456", bag.TagNumber, "Bag tag.");
        Check.Equal("LH", bag.AirlineCode, "Airline code.");
        Check.Equal("400", bag.FlightNumber, "Flight number.");
        Check.Equal("JOHN DOE", bag.Passenger?.Name, "Passenger name.");
        Check.Equal(BaggageStatus.Active, bag.Status, "A BSM makes the bag active.");
        var ev = await db.DepartureBaggageEvents.SingleAsync(TestContext.Current.CancellationToken);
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
        Check.True(await db.ParsedPassengers.CountAsync(TestContext.Current.CancellationToken) == 0, "No passenger row.");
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
