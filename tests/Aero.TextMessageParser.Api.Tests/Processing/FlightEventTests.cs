using Aero.TextMessageParser.Api.Tests.Infrastructure;
using Aero.TextMessageParser.Domain;
using Aero.TextMessageParser.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using static Aero.TextMessageParser.Api.Tests.Infrastructure.MessagePipeline;
using static Aero.TextMessageParser.Api.Tests.Infrastructure.SampleMessages;

namespace Aero.TextMessageParser.Api.Tests.Processing;

public class FlightEventTests
{
    private static string Fom() => BcmText("FOM", V, F);
    private static string Fcm() => BcmText("FCM", V, F);

    private static Task<List<DepartureFlightEvent>> EventsAsync(TextMessageParserDbContext db) =>
        db.DepartureFlightEvents.OrderBy(e => e.Id).ToListAsync(TestContext.Current.CancellationToken);

    [Fact(DisplayName = "FOM and FCM: one event each, on the airline, number, date and airport of the message")]
    public async Task Fom_and_fcm_are_events()
    {
        using var db = TestDbContextFactory.Create();
        await SendAsync(db, Fom(), T0);
        await SendAsync(db, Fcm(), T0.AddHours(1));

        var events = await EventsAsync(db);
        Check.SequenceEqual(["FOM", "FCM"], events.Select(e => e.MessageType), "Message types.");
        var ev = events[0];
        Check.True(ev.AirlineCode == "LH" && ev.FlightNumber == "400" && ev.FlightDate == "12NOV" && ev.Airport == "FRA", "The flight, at the airport of .V.");
        Check.True(events.All(e => e.Applied && !e.IsConsumed), "To be published.");
    }

    [Fact(DisplayName = "The same FOM text received again is a duplicate: no second event")]
    public async Task Same_text_twice_is_one_event()
    {
        using var db = TestDbContextFactory.Create();
        await SendAsync(db, Fom(), T0);
        var second = await SendAsync(db, Fom(), T0.AddMinutes(1));

        Check.True(second.IsDuplicate, "Duplicate.");
        Check.Equal(1, (await EventsAsync(db)).Count, "One event.");
    }

    [Fact(DisplayName = "A multi-sector flight: each event carries the destinations named so far, without duplicates, in the order first seen")]
    public async Task Destinations_accumulate()
    {
        using var db = TestDbContextFactory.Create();
        await SendAsync(db, Fom(), T0);                                                              // JFK
        await SendAsync(db, BcmText("FCM", ".V/2LFRA", ".F/LH400/12NOV/EWR/Y"), T0.AddHours(1));     // EWR
        await SendAsync(db, BcmText("FOM", ".V/3LFRA", ".F/LH400/12NOV/JFK/J"), T0.AddHours(2));     // JFK again
        await SendAsync(db, BcmText("FCM", ".V/4LFRA", ".F/LH400/12NOV"), T0.AddHours(3));           // names none

        var events = await EventsAsync(db);
        Check.SequenceEqual(["JFK"], events[0].Destinations, "First.");
        Check.SequenceEqual(["JFK", "EWR"], events[1].Destinations, "Second added.");
        Check.SequenceEqual(["JFK", "EWR"], events[2].Destinations, "No duplicate.");
        Check.SequenceEqual(["JFK", "EWR"], events[3].Destinations, "Carried on by a message without a destination.");
        Check.True(events[3].Destination is null, "The destination of the message itself stays null.");
    }

    [Fact(DisplayName = "A third destination replaces the final one: only the next and the final are kept")]
    public async Task At_most_two_destinations_are_kept()
    {
        using var db = TestDbContextFactory.Create();
        await SendAsync(db, Fom(), T0);                                                              // JFK
        await SendAsync(db, BcmText("FOM", ".V/2LFRA", ".F/LH400/12NOV/EWR/Y"), T0.AddHours(1));     // EWR
        await SendAsync(db, BcmText("FOM", ".V/3LFRA", ".F/LH400/12NOV/BOS/Y"), T0.AddHours(2));     // BOS

        Check.SequenceEqual(["JFK", "BOS"], (await EventsAsync(db))[2].Destinations, "First and last.");
    }

    [Fact(DisplayName = "Destinations are per flight: another airport, date or number starts empty")]
    public async Task Destinations_are_per_flight()
    {
        using var db = TestDbContextFactory.Create();
        await SendAsync(db, Fom(), T0);
        await SendAsync(db, BcmText("FOM", ".V/7LMUC", ".F/LH400/12NOV"), T0);
        await SendAsync(db, BcmText("FOM", V, ".F/LH400/13NOV"), T0);
        await SendAsync(db, BcmText("FOM", V, ".F/LH401/12NOV"), T0);

        Check.SequenceEqual([1, 0, 0, 0], (await EventsAsync(db)).Select(e => e.Destinations.Count), "Only the first names one.");
    }

    [Fact(DisplayName = "DBM names no destination of the flight, but carries those known")]
    public async Task Dbm_adds_no_destination()
    {
        using var db = TestDbContextFactory.Create();
        await SendAsync(db, BcmText("DBM", V, F), T0);
        await SendAsync(db, BcmText("FOM", ".V/2LFRA", ".F/LH400/12NOV/EWR/Y"), T0.AddMinutes(1));
        await SendAsync(db, BcmText("DBM", ".V/3LFRA", F), T0.AddMinutes(2));

        var events = await EventsAsync(db);
        Check.Equal(0, events[0].Destinations.Count, "Nothing known before the first FOM.");
        Check.SequenceEqual(["EWR"], events[2].Destinations, "The .F of the DBM (JFK) is not added.");
    }

    [Fact(DisplayName = "A BCM is still in the bag feed (no change for existing consumers) and also in the flight feed")]
    public async Task Bcm_stays_in_the_bag_events()
    {
        using var db = TestDbContextFactory.Create();
        await SendAsync(db, Fom(), T0);

        Check.Equal(1, await db.DepartureBaggageEvents.CountAsync(e => e.MessageType == "BCMFOM", TestContext.Current.CancellationToken), "Bag event kept.");
        Check.Equal(1, (await EventsAsync(db)).Count, "Flight event added.");
    }
}

/// <summary>Flight events on a real PostgreSQL database (Docker): the migrated schema and what is published.</summary>
[Trait("Kind", "Postgres")]
public class FlightPostgresTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact(DisplayName = "Postgres: the flight events are published in id order with the destinations of their flight, once")]
    public async Task Flight_events_are_published()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await using var db = PostgresFixture.CreateContext(cs);
        await SendAsync(db, BcmText("FOM", V, F), T0);
        await SendAsync(db, BcmText("FOM", ".V/2LFRA", ".F/LH400/12NOV/EWR/Y"), T0.AddHours(1));
        await SendAsync(db, BcmText("FCM", V, ".F/LH400/12NOV"), T0.AddHours(2));
        await SendAsync(db, BcmText("FOM", V, ".F/LH401/12NOV"), T0.AddHours(3));

        var publisher = new CapturingPublisher();
        await publisher.RunAsync(db, batchSize: 1);

        var events = publisher.Flights;
        Check.SequenceEqual(["FOM", "FOM", "FCM", "FOM"], events.Select(e => e.MessageType), "Events in id order, over several batches.");
        Check.True(events[0] is { NextDestination: "JFK", FinalDestination: "JFK" } && events[0].Destinations.SequenceEqual(["JFK"]), "Single destination.");
        Check.True(events[2] is { Destination: null, NextDestination: "JFK", FinalDestination: "EWR" } && events[2].Destinations.SequenceEqual(["JFK", "EWR"]),
            "Both sectors, also on a message that names none.");
        Check.True(events[3] is { NextDestination: null, FinalDestination: null } && events[3].Destinations.Count == 0, "No destination known.");
        var again = new CapturingPublisher();
        await again.RunAsync(db);
        Check.Equal(0, again.Messages.Count, "Confirmed events are not published again.");
    }
}
