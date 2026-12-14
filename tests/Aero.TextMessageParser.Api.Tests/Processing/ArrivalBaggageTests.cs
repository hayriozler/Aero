using Aero.TextMessageParser.Api.Tests.Infrastructure;
using Aero.TextMessageParser.Application.Services;
using Microsoft.EntityFrameworkCore;
using static Aero.TextMessageParser.Api.Tests.Infrastructure.MessagePipeline;
using static Aero.TextMessageParser.Api.Tests.Infrastructure.SampleMessages;

namespace Aero.TextMessageParser.Api.Tests.Processing;

/// <summary>The arrival (inbound-only) bag side: routing, events and the feed.</summary>
[Trait("Kind", "Postgres")]
public class ArrivalBaggageTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private const string _term = ".V/1XFRA";
    private const string _inbound = ".I/LH100/11NOV/JFK/Y";
    private const string _seat = ".S/Y/12A/C/001";

    private static string Term(params string[] body) => BsmText([_term, .. body]);

    [Fact(DisplayName = "Routing: .I and no .F/.O is arrival; .F or .O keeps it on the departure side (the .I is kept as inbound info); a bag without a tag stays departure")]
    public void Routing_rule()
    {
        Check.True(BagMessageRouting.SideOf(hasOutbound: false, onwardCount: 0, inboundCount: 1) == BagSide.Arrival, ".I only is arrival.");
        Check.True(BagMessageRouting.SideOf(hasOutbound: true, onwardCount: 0, inboundCount: 1) == BagSide.Departure, ".F and .I is departure.");
        Check.True(BagMessageRouting.SideOf(hasOutbound: false, onwardCount: 1, inboundCount: 1) == BagSide.Departure, ".O and .I is departure (transfer).");
        Check.True(BagMessageRouting.SideOf(hasOutbound: false, onwardCount: 0, inboundCount: 0) == BagSide.Departure, "Nothing named is departure.");
    }

    [Fact(DisplayName = "A terminating BSM (.I, no .F) is an arrival event with the inbound flight and passenger; no departure event")]
    public async Task Terminating_bsm_is_an_arrival_event()
    {
        using var db = TestDbContextFactory.Create();
        await SendAsync(db, Term(_inbound, N1, P, _seat), T0);

        var e = await db.ArrivalBaggageEvents.SingleAsync(TestContext.Current.CancellationToken);
        Check.True(e.Applied && e.MessageType == "BSM" && e.TagNumber == "0220123456", "The event describes the message.");
        Check.True(e.AirlineCode == "LH" && e.FlightNumber == "100" && e.FlightDate == "11NOV" && e.Origin == "JFK", "Inbound flight from .I.");
        Check.True(e.SourceAirport == "FRA" && e.SourceIndicator == 'X', "Arrival airport is the .V airport, terminating.");
        Check.Equal("JFK", e.ReadData().Inbounds.Single().Origin, "Inbound info in the event data.");
        Check.True(e.ReadData().Passenger is { Name: "JOHN DOE", SeatNumber: "12A" }, "Passenger in the event data.");
        Check.Equal(0, await db.DepartureBaggageEvents.CountAsync(TestContext.Current.CancellationToken), "No departure event.");
    }

    [Fact(DisplayName = "A BSM with .F (or .O) stays on the departure side and keeps its .I as inbound info in the event")]
    public async Task Departure_message_keeps_inbound_info()
    {
        using var db = TestDbContextFactory.Create();
        await SendAsync(db, BsmText(V, ".I/LH100/11NOV/JFK/Y", F, N1, P), T0);

        Check.Equal(0, await db.ArrivalBaggageEvents.CountAsync(TestContext.Current.CancellationToken), "No arrival event.");
        var inbound = (await db.DepartureBaggageEvents.SingleAsync(TestContext.Current.CancellationToken)).ReadData().Inbounds!.Single();
        Check.True(inbound.AirlineCode == "LH" && inbound.FlightNumber == "100" && inbound.Origin == "JFK", "The .I is in the event data.");
    }

    [Fact(DisplayName = "BSM CHG, BSM DEL and BPM of a terminating bag are arrival events, in the order processed")]
    public async Task Chg_del_and_bpm_are_events()
    {
        using var db = TestDbContextFactory.Create();
        await SendAsync(db, ChgText(_term, ".I/LH100/11NOV/CDG/Y", N1, P, ".S/Y/14C/C/001"), T0.AddMinutes(5));
        await SendAsync(db, DelText(_term, _inbound, N1), T0.AddMinutes(10));
        await SendAsync(db, Build("BPM", null, NativeNewLine, _term, ".J/R/50377/T4103/23JAN/183533L/T4C3", _inbound, N1), T0);   // older

        var events = await db.ArrivalBaggageEvents.OrderBy(e => e.Id).ToListAsync(TestContext.Current.CancellationToken);
        Check.SequenceEqual(["BSMCHG", "BSMDEL", "BPM"], events.Select(e => e.MessageType), "Message types.");
        Check.True(events.All(e => e.Applied), "No order check: all are to be published.");
        Check.Equal("CDG", events[0].Origin, "Origin of the CHG.");
        Check.Equal("50377", events[2].ReadData().Processing!.Info!.AgentId, "Processing data of the BPM.");
    }

    [Fact(DisplayName = "Two tags in one message give two events; the same text again adds nothing")]
    public async Task Several_tags_and_repeat()
    {
        using var db = TestDbContextFactory.Create();
        var stored = await SendAsync(db, Term(_inbound, ".N/0220123456002", P), T0);
        Check.Equal(2, await db.ArrivalBaggageEvents.CountAsync(TestContext.Current.CancellationToken), "Two bags (consecutive tags).");

        var duplicate = await SendAsync(db, Term(_inbound, ".N/0220123456002", P), T0.AddMinutes(1));
        Check.True(duplicate.IsDuplicate && duplicate.Id == stored.Id, "The repeated text is a duplicate and is not processed again.");
        Check.Equal(2, await db.ArrivalBaggageEvents.CountAsync(TestContext.Current.CancellationToken), "No new events.");
    }

    [Fact(DisplayName = "Postgres: the arrival events are published once, in id order")]
    public async Task Arrival_events_are_published()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await using (var db = PostgresFixture.CreateContext(cs))
        {
            await SendAsync(db, Term(_inbound, N1, P, _seat), T0);
            await SendAsync(db, Term(_inbound, N2, P), T0.AddMinutes(1));
            await SendAsync(db, Term(".I/LH100/11NOV/JFK/Y", N3, P), T0.AddMinutes(2));
            await SendAsync(db, BsmText(V, F, N1, P), T0.AddMinutes(3)); // departure: not an arrival event
        }

        var published = await CapturingPublisher.PublishAllAsync(cs);

        var arrivals = published.Arrivals;
        Check.SequenceEqual(["0220123456", "0220123457", "0220123458"], arrivals.Select(e => e.TagNumber), "Arrival events only, in id order.");
        var first = arrivals[0];
        Check.True(first.AirlineCode == "LH" && first.FlightNumber == "100" && first.FlightDate == "11NOV" && first.Origin == "JFK" && first.InboundClass == 'Y', "Inbound flight in the message.");
        Check.True(first.ArrivalAirport == "FRA" && first.Passenger?.SeatNumber == "12A" && first.Inbounds.Count == 1, "Arrival airport, passenger, inbounds.");
        Check.Equal(1, published.Departures.Count, "Only the departure bag is a departure event.");
        Check.Equal(0, (await CapturingPublisher.PublishAllAsync(cs)).Messages.Count, "A confirmed event is not published again.");
    }
}
