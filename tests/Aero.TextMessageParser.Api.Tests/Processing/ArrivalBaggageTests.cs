using System.Net;
using Aero.TextMessageParser.Api.Tests.Infrastructure;
using Aero.TextMessageParser.Application.Services;
using Aero.TextMessageParser.Contracts.Responses;
using Aero.TextMessageParser.Domain;
using Aero.TextMessageParser.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Aero.TextMessageParser.Api.Tests.Infrastructure.MessagePipeline;
using static Aero.TextMessageParser.Api.Tests.Infrastructure.SampleMessages;

namespace Aero.TextMessageParser.Api.Tests.Processing;

/// <summary>The arrival (inbound-only) bag side: routing, state, order, history, the feed and the PostgreSQL guards.</summary>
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

    [Fact(DisplayName = "A terminating BSM (.I, no .F) creates an arrival bag with the inbound flight inline, a passenger and an event; no departure row")]
    public async Task Terminating_bsm_creates_an_arrival_bag()
    {
        using var db = TestDbContextFactory.Create();
        await SendAsync(db, Term(_inbound, N1, P, _seat), T0);

        var bag = await db.ParsedArrivalBaggages.Include(b => b.Passenger).SingleAsync(TestContext.Current.CancellationToken);
        Check.Equal("0220123456", bag.TagNumber, "Tag.");
        Check.True(bag.AirlineCode == "LH" && bag.FlightNumber == "100" && bag.FlightDate == "11NOV", "Inbound flight from .I.");
        Check.Equal("JFK", bag.OriginAirport, "Origin is the .I airport.");
        Check.Equal('Y', bag.InboundClass, "Class of .I.");
        Check.Equal("FRA", bag.ArrivalAirport, "Arrival airport is the .V airport.");
        Check.Equal('X', bag.SourceIndicator, "Terminating.");
        Check.Equal(BaggageStatus.Active, bag.Status, "Active.");
        Check.Equal("JOHN DOE", bag.Passenger!.Name, "Passenger linked through ParsedPassengers.");
        Check.Equal("12A", bag.Passenger.SeatNumber, "Seat.");
        Check.Equal(0, await db.ParsedDepartureBaggages.CountAsync(TestContext.Current.CancellationToken), "Nothing on the departure side.");
        Check.Equal(0, await db.DepartureBaggageEvents.CountAsync(TestContext.Current.CancellationToken), "No departure event.");
        var e = await db.ArrivalBaggageEvents.SingleAsync(TestContext.Current.CancellationToken);
        Check.True(e.Applied && e.MessageType == "BSM" && e.TagNumber == bag.TagNumber && e.Origin == "JFK", "The event describes the message.");
        Check.Equal("JFK", e.ReadData().Inbounds.Single().Origin, "Inbound info in the event data.");
    }

    [Fact(DisplayName = "A BSM with .F (or .O) stays on the departure side and keeps its .I as inbound info in the event")]
    public async Task Departure_message_keeps_inbound_info()
    {
        using var db = TestDbContextFactory.Create();
        await SendAsync(db, BsmText(V, ".I/LH100/11NOV/JFK/Y", F, N1, P), T0);

        Check.Equal(1, await db.ParsedDepartureBaggages.CountAsync(TestContext.Current.CancellationToken), "Departure bag.");
        Check.Equal(0, await db.ParsedArrivalBaggages.CountAsync(TestContext.Current.CancellationToken), "No arrival bag.");
        var inbound = (await db.DepartureBaggageEvents.SingleAsync(TestContext.Current.CancellationToken)).ReadData().Inbounds!.Single();
        Check.True(inbound.AirlineCode == "LH" && inbound.FlightNumber == "100" && inbound.Origin == "JFK", "The .I is in the event data.");
    }

    [Fact(DisplayName = "BSM CHG updates the arrival bag and passenger; BSM DEL marks it deleted; a newer BSM activates it again")]
    public async Task Chg_del_and_bsm_again()
    {
        using var db = TestDbContextFactory.Create();
        await SendAsync(db, Term(_inbound, N1, P, _seat), T0);
        await SendAsync(db, ChgText(_term, ".I/LH100/11NOV/CDG/Y", N1, P, ".S/Y/14C/C/001"), T0.AddMinutes(5));
        var bag = await db.ParsedArrivalBaggages.Include(b => b.Passenger).SingleAsync(TestContext.Current.CancellationToken);
        Check.Equal("CDG", bag.OriginAirport, "CHG changes the origin.");
        Check.Equal("14C", bag.Passenger!.SeatNumber, "CHG changes the seat.");

        await SendAsync(db, DelText(_term, _inbound, N1), T0.AddMinutes(10));
        bag = await db.ParsedArrivalBaggages.SingleAsync(TestContext.Current.CancellationToken);
        Check.Equal(BaggageStatus.Deleted, bag.Status, "Deleted.");
        Check.True(bag.StatusChangedAtUtc == T0.AddMinutes(10), "Status time is the message time.");

        await SendAsync(db, Term(_inbound, N1, P, ".S/Y/16F/C/001"), T0.AddMinutes(20));
        Check.Equal(BaggageStatus.Active, (await db.ParsedArrivalBaggages.SingleAsync(TestContext.Current.CancellationToken)).Status, "Active again.");
        Check.Equal(4, await db.ArrivalBaggageEvents.CountAsync(TestContext.Current.CancellationToken), "All four messages are in the history.");
    }

    [Fact(DisplayName = "Order: an older BSM cannot overwrite a newer BSM DEL; it is history only and not in the feed")]
    public async Task Older_bsm_after_newer_del_is_history_only()
    {
        using var db = TestDbContextFactory.Create();
        await SendAsync(db, DelText(_term, _inbound, N1), T0.AddMinutes(10));
        await SendAsync(db, Term(_inbound, N1, P, _seat), T0);

        Check.Equal(BaggageStatus.Deleted, (await db.ParsedArrivalBaggages.SingleAsync(TestContext.Current.CancellationToken)).Status, "The newer DEL stays.");
        var events = await db.ArrivalBaggageEvents.OrderBy(e => e.Id).ToListAsync(TestContext.Current.CancellationToken);
        Check.SequenceEqual([true, false], events.Select(e => e.Applied), "The older BSM is not applied.");
    }

    [Fact(DisplayName = "A BPM with .I and no .F/.O adds processing data to the arrival bag and changes no status")]
    public async Task Bpm_adds_processing_data()
    {
        using var db = TestDbContextFactory.Create();
        await SendAsync(db, Term(_inbound, N1, P), T0);
        await SendAsync(db, DelText(_term, _inbound, N1), T0.AddMinutes(5));
        await SendAsync(db, Build("BPM", null, NativeNewLine, _term, ".J/R/50377/T4103/23JAN/183533L/T4C3", _inbound, N1), T0.AddMinutes(10));

        var bag = await db.ParsedArrivalBaggages.SingleAsync(TestContext.Current.CancellationToken);
        Check.Equal(BaggageStatus.Deleted, bag.Status, "A BPM does not reactivate a deleted bag.");
        Check.True(bag.ProcessingData!.Contains("50377"), "Processing data stored.");
        Check.Equal("BPM", (await db.ArrivalBaggageEvents.OrderBy(e => e.Id).LastAsync(TestContext.Current.CancellationToken)).MessageType, "BPM event.");
    }

    [Fact(DisplayName = "Two tags in one message give two bags and two events; the same message processed again changes nothing (idempotent)")]
    public async Task Several_tags_and_repeat()
    {
        using var db = TestDbContextFactory.Create();
        var stored = await SendAsync(db, Term(_inbound, ".N/0220123456002", P), T0);
        Check.Equal(2, await db.ParsedArrivalBaggages.CountAsync(TestContext.Current.CancellationToken), "Two bags (consecutive tags).");
        Check.Equal(1, await db.ParsedPassengers.CountAsync(TestContext.Current.CancellationToken), "One passenger.");

        var duplicate = await SendAsync(db, Term(_inbound, ".N/0220123456002", P), T0.AddMinutes(1));
        Check.True(duplicate.IsDuplicate && duplicate.Id == stored.Id, "The repeated text is a duplicate and is not processed again.");
        Check.Equal(2, await db.ArrivalBaggageEvents.CountAsync(TestContext.Current.CancellationToken), "No new events.");
    }

    [Fact(DisplayName = "Postgres: the arrival tables, unique indexes and the feed endpoints work on the migrated schema (list, afterId, acknowledge)")]
    public async Task Api_feed_and_acknowledge()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        using var factory = new ApiFactory(removeProcessingService: true, cs);
        using var client = factory.CreateClient();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TextMessageParserDbContext>();
            await SendAsync(db, Term(_inbound, N1, P, _seat), T0);
            await SendAsync(db, Term(_inbound, N2, P), T0.AddMinutes(1));
            await SendAsync(db, Term(".I/LH100/11NOV/JFK/Y", N3, P), T0.AddMinutes(2));
            await SendAsync(db, BsmText(V, F, N1, P), T0.AddMinutes(3)); // departure: not in this feed
        }

        var feed = await client.GetFromJsonAsync<List<ArrivalBaggageEventResponse>>("/api/arrivalbaggageevents", TestContext.Current.CancellationToken);
        Check.SequenceEqual(["0220123456", "0220123457", "0220123458"], feed!.Select(e => e.TagNumber), "Arrival events only, in id order.");
        var first = feed![0];
        Check.True(first.AirlineCode == "LH" && first.FlightNumber == "100" && first.FlightDate == "11NOV" && first.Origin == "JFK" && first.InboundClass == 'Y', "Inbound flight in the response.");
        Check.True(first.ArrivalAirport == "FRA" && first.Passenger?.SeatNumber == "12A" && first.Inbounds.Count == 1, "Arrival airport, passenger, inbounds.");
        var page = await client.GetFromJsonAsync<List<ArrivalBaggageEventResponse>>($"/api/arrivalbaggageevents?afterId={first.Id}&limit=1", TestContext.Current.CancellationToken);
        Check.SequenceEqual([feed[1].Id], page!.Select(e => e.Id), "afterId and limit page forward.");

        var ack = await client.PostAsJsonAsync("/api/arrivalbaggageevents/consumed", new { ids = new[] { first.Id, feed[1].Id, first.Id } }, TestContext.Current.CancellationToken);
        Check.Equal(2, (await ack.Content.ReadFromJsonAsync<ConsumedResponse>(TestContext.Current.CancellationToken))?.Updated, "Two acknowledged.");
        Check.Equal(1, (await client.GetFromJsonAsync<List<ArrivalBaggageEventResponse>>("/api/arrivalbaggageevents", TestContext.Current.CancellationToken))!.Count, "Acknowledged events leave the feed.");
        Check.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/arrivalbaggageevents/consumed", new { ids = Array.Empty<long>() }, TestContext.Current.CancellationToken)).StatusCode, "Empty ids are rejected.");

        var departure = await client.GetFromJsonAsync<List<ParsedMessageResponse>>("/api/parsedmessages", TestContext.Current.CancellationToken);
        Check.Equal(1, departure!.Count, "The departure feed has only the departure bag.");
    }

    [Fact(DisplayName = "Postgres: the unique index on arrival bags is the final guard; two messages for the same bag at the same time end in one row")]
    public async Task Concurrent_processing_creates_one_arrival_bag()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        long idA, idB;
        await using (var db = PostgresFixture.CreateContext(cs))
        {
            idA = (await ReceiveAsync(db, Term(_inbound, N1, P, _seat), T0)).Id;
            idB = (await ReceiveAsync(db, Term(_inbound, N1, P, ".S/Y/14C/C/001"), T0.AddMinutes(1))).Id;
        }

        async Task<Exception?> Process(long id)
        {
            try
            {
                await using var db = PostgresFixture.CreateContext(cs);
                await ProcessAsync(db, id);
                return null;
            }
            catch (Exception ex) { return ex; }
        }
        var failures = (await Task.WhenAll(Process(idA), Process(idB))).Where(e => e is not null).ToList();
        Check.True(failures.All(e => FailureClassifier.IsTransient(e!)), "A lost race is a database failure the service retries, nothing else.");
        foreach (var _ in failures)
        {
            await using var retry = PostgresFixture.CreateContext(cs);
            foreach (var id in new[] { idA, idB })
                if (!await retry.ArrivalBaggageEvents.AnyAsync(e => e.TextMessageId == id, TestContext.Current.CancellationToken))
                    await ProcessAsync(retry, id);
        }

        await using var check = PostgresFixture.CreateContext(cs);
        Check.Equal(1, await check.ParsedArrivalBaggages.CountAsync(TestContext.Current.CancellationToken), "One arrival bag row, whatever the interleaving.");
        Check.Equal(2, await check.ArrivalBaggageEvents.CountAsync(TestContext.Current.CancellationToken), "Both messages are in the history.");
        Check.Equal("14C", (await check.ParsedArrivalBaggages.Include(b => b.Passenger).SingleAsync(TestContext.Current.CancellationToken)).Passenger!.SeatNumber, "The newer message wins.");

        await using var other = PostgresFixture.CreateContext(cs);
        other.ParsedArrivalBaggages.Add(ParsedArrivalBaggage.Create("0220123456", "LH", "100", "11NOV", new DateOnly(2026, 11, 11), 99, T0, 0));
        await Assert.ThrowsAsync<DbUpdateException>(() => other.SaveChangesAsync(TestContext.Current.CancellationToken));
    }
}
