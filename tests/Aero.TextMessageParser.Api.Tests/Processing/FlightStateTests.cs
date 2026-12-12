using System.Net;
using Aero.TextMessageParser.Api.Tests.Infrastructure;
using Aero.TextMessageParser.Contracts.Responses;
using Aero.TextMessageParser.Domain;
using Aero.TextMessageParser.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Aero.TextMessageParser.Api.Tests.Infrastructure.MessagePipeline;
using static Aero.TextMessageParser.Api.Tests.Infrastructure.SampleMessages;

namespace Aero.TextMessageParser.Api.Tests.Processing;

public class FlightStateTests
{
    private static string Fom() => BcmText("FOM", V, F);
    private static string Fcm() => BcmText("FCM", V, F);

    [Fact(DisplayName = "FOM opens a flight: one flight row keyed on airline, number, date and airport, and one event")]
    public async Task Fom_opens_the_flight()
    {
        using var db = TestDbContextFactory.Create();
        await SendAsync(db, Fom(), T0);

        var flight = await db.ParsedDepartureFlights.SingleAsync(TestContext.Current.CancellationToken);
        Check.Equal("LH", flight.AirlineCode, "Airline.");
        Check.Equal("400", flight.FlightNumber, "Number.");
        Check.Equal("12NOV", flight.FlightDate, "Date.");
        Check.Equal("FRA", flight.Airport, "The airport of .V.");
        Check.Equal(FlightState.Open, flight.State, "Open.");
        Check.True(flight.OpenedAtUtc == T0 && flight.ClosedAtUtc is null, "Opened at the message time, not closed.");
        var ev = await db.DepartureFlightEvents.SingleAsync(TestContext.Current.CancellationToken);
        Check.True(ev.Applied && !ev.IsConsumed && ev.MessageType == "FOM", "An applied, unconsumed FOM event.");
    }

    [Fact(DisplayName = "FCM after FOM closes the same flight row")]
    public async Task Fcm_closes_the_flight()
    {
        using var db = TestDbContextFactory.Create();
        await SendAsync(db, Fom(), T0);
        await SendAsync(db, Fcm(), T0.AddHours(1));

        var flight = await db.ParsedDepartureFlights.SingleAsync(TestContext.Current.CancellationToken);
        Check.Equal(FlightState.Closed, flight.State, "Closed.");
        Check.True(flight.ClosedAtUtc == T0.AddHours(1) && flight.StateChangedAtUtc == T0.AddHours(1), "Close time is the message time.");
        Check.Equal(2, await db.DepartureFlightEvents.CountAsync(TestContext.Current.CancellationToken), "Both are in the history.");
    }

    [Fact(DisplayName = "A repeated FOM (different text, same flight) adds an event but no flight row and no state change")]
    public async Task Repeated_fom_does_not_duplicate_the_flight()
    {
        using var db = TestDbContextFactory.Create();
        await SendAsync(db, Fom(), T0);
        await SendAsync(db, BcmText("FOM", ".V/1LFRA", F), T0.AddMinutes(5));

        var flight = await db.ParsedDepartureFlights.SingleAsync(TestContext.Current.CancellationToken);
        Check.Equal(FlightState.Open, flight.State, "Still open.");
        Check.True(flight.StateChangedAtUtc == T0, "The state did not change, so neither does its time.");
        Check.Equal(2, await db.DepartureFlightEvents.CountAsync(TestContext.Current.CancellationToken), "Each message is one event.");
    }

    [Fact(DisplayName = "The same FOM text received again is a duplicate: no second event")]
    public async Task Same_text_twice_is_one_event()
    {
        using var db = TestDbContextFactory.Create();
        await SendAsync(db, Fom(), T0);
        var second = await SendAsync(db, Fom(), T0.AddMinutes(1));

        Check.True(second.IsDuplicate, "Duplicate.");
        Check.Equal(1, await db.DepartureFlightEvents.CountAsync(TestContext.Current.CancellationToken), "One event.");
    }

    [Fact(DisplayName = "Out of order: an older FOM cannot reopen a flight a newer FCM closed; it is history only")]
    public async Task Older_fom_does_not_reopen()
    {
        using var db = TestDbContextFactory.Create();
        await SendAsync(db, Fcm(), T0.AddHours(1));
        await SendAsync(db, Fom(), T0);

        var flight = await db.ParsedDepartureFlights.SingleAsync(TestContext.Current.CancellationToken);
        Check.Equal(FlightState.Closed, flight.State, "Stays closed.");
        Check.True(flight.OpenedAtUtc is null, "The older FOM did not touch the flight.");
        var events = await db.DepartureFlightEvents.OrderBy(e => e.Id).ToListAsync(TestContext.Current.CancellationToken);
        Check.SequenceEqual([true, false], events.Select(e => e.Applied), "The older one is not applied.");
    }

    [Fact(DisplayName = "A FOM newer than the FCM reopens the flight")]
    public async Task Newer_fom_reopens()
    {
        using var db = TestDbContextFactory.Create();
        await SendAsync(db, Fom(), T0);
        await SendAsync(db, Fcm(), T0.AddHours(1));
        await SendAsync(db, BcmText("FOM", ".V/2LFRA", F), T0.AddHours(2));

        var flight = await db.ParsedDepartureFlights.SingleAsync(TestContext.Current.CancellationToken);
        Check.Equal(FlightState.Open, flight.State, "Open again.");
        Check.True(flight.OpenedAtUtc == T0.AddHours(2), "Reopened at the new time.");
    }

    [Fact(DisplayName = "The same flight at another airport or on another date is another flight")]
    public async Task Flight_key_includes_airport_and_date()
    {
        using var db = TestDbContextFactory.Create();
        await SendAsync(db, Fom(), T0);
        await SendAsync(db, BcmText("FOM", ".V/7LMUC", F), T0);
        await SendAsync(db, BcmText("FOM", V, ".F/LH400/13NOV/JFK/Y"), T0);

        Check.Equal(3, await db.ParsedDepartureFlights.CountAsync(TestContext.Current.CancellationToken), "Three keys, three flights.");
    }

    [Fact(DisplayName = "FOM stores the destination of .F on the event and as the first destination of the flight")]
    public async Task Fom_records_the_destination()
    {
        using var db = TestDbContextFactory.Create();
        await SendAsync(db, Fom(), T0);

        var flight = await db.ParsedDepartureFlights.Include(f => f.Destinations).SingleAsync(TestContext.Current.CancellationToken);
        Check.SequenceEqual(["JFK"], flight.Destinations.Select(d => d.Airport), "One destination.");
        Check.True(flight.NextDestination == "JFK" && flight.FinalDestination == "JFK", "Next and final are both JFK for a single destination.");
        Check.Equal("JFK", (await db.DepartureFlightEvents.SingleAsync(TestContext.Current.CancellationToken)).Destination, "On the event.");
    }

    [Fact(DisplayName = "A flight collects several destinations: no duplicate for a repeated one, an older message does not reorder the list, the key stays one row")]
    public async Task Destinations_are_a_collection()
    {
        using var db = TestDbContextFactory.Create();
        await SendAsync(db, Fom(), T0);                                                              // JFK
        await SendAsync(db, BcmText("FCM", ".V/2LFRA", ".F/LH400/12NOV/EWR/Y"), T0.AddHours(1));     // EWR
        await SendAsync(db, BcmText("FOM", ".V/3LFRA", ".F/LH400/12NOV/JFK/J"), T0.AddHours(2));     // JFK again
        await SendAsync(db, BcmText("FOM", ".V/4LFRA", ".F/LH400/12NOV/BOS/Y"), T0.AddMinutes(-30)); // older message, new destination

        var flight = await db.ParsedDepartureFlights.Include(f => f.Destinations).SingleAsync(TestContext.Current.CancellationToken);
        Check.SequenceEqual(["JFK", "EWR", "BOS"], flight.Destinations.OrderBy(d => d.Sequence).Select(d => d.Airport), "First seen first, no duplicate.");
        Check.SequenceEqual([1, 2, 3], flight.Destinations.OrderBy(d => d.Sequence).Select(d => d.Sequence), "Sequences are stable.");
        Check.True(flight.NextDestination == "JFK" && flight.FinalDestination == "BOS", "Next is the first seen, final is the last of the list.");
        Check.Equal(4, await db.DepartureFlightEvents.CountAsync(TestContext.Current.CancellationToken), "Each message has its event with its own destination.");
    }

    [Fact(DisplayName = "A .F without destination adds no destination row")]
    public async Task Fom_without_destination()
    {
        using var db = TestDbContextFactory.Create();
        await SendAsync(db, BcmText("FOM", V, ".F/LH400/12NOV"), T0);

        var flight = await db.ParsedDepartureFlights.Include(f => f.Destinations).SingleAsync(TestContext.Current.CancellationToken);
        Check.Equal(0, flight.Destinations.Count, "None.");
        Check.True(flight.NextDestination is null && flight.FinalDestination is null, "Next and final are null.");
        Check.True((await db.DepartureFlightEvents.SingleAsync(TestContext.Current.CancellationToken)).Destination is null, "Null on the event.");
    }

    [Fact(DisplayName = "DBM is history only: no flight is created and the state of a known flight does not change")]
    public async Task Dbm_is_history_only()
    {
        using var db = TestDbContextFactory.Create();
        await SendAsync(db, BcmText("DBM", V, F), T0);
        Check.Equal(0, await db.ParsedDepartureFlights.CountAsync(TestContext.Current.CancellationToken), "No flight from a DBM alone.");

        await SendAsync(db, Fom(), T0.AddMinutes(1));
        await SendAsync(db, BcmText("DBM", ".V/2LFRA", F), T0.AddMinutes(2));
        var flight = await db.ParsedDepartureFlights.SingleAsync(TestContext.Current.CancellationToken);
        Check.Equal(FlightState.Open, flight.State, "State unchanged by a DBM.");
        Check.Equal(3, await db.DepartureFlightEvents.CountAsync(TestContext.Current.CancellationToken), "All three are history.");
    }

    [Fact(DisplayName = "A BCM is still in the bag feed (no change for existing consumers) and also in the flight feed")]
    public async Task Bcm_stays_in_the_bag_events()
    {
        using var db = TestDbContextFactory.Create();
        await SendAsync(db, Fom(), T0);

        Check.Equal(1, await db.DepartureBaggageEvents.CountAsync(e => e.MessageType == "BCMFOM", TestContext.Current.CancellationToken), "Bag event kept.");
        Check.Equal(1, await db.DepartureFlightEvents.CountAsync(TestContext.Current.CancellationToken), "Flight event added.");
    }
}

/// <summary>Flight state on a real PostgreSQL database (Docker): the migration, the unique index and the feed endpoints.</summary>
[Trait("Kind", "Postgres")]
public class FlightPostgresTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact(DisplayName = "Postgres: the unique index rejects a second row for the same flight and airport")]
    public async Task Unique_index_rejects_a_second_flight_row()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await using var db = PostgresFixture.CreateContext(cs);
        await SendAsync(db, BcmText("FOM", V, F), T0);

        await using var other = PostgresFixture.CreateContext(cs);
        other.ParsedDepartureFlights.Add(ParsedDepartureFlight.Create("LH", "400", "12NOV", new DateOnly(2026, 11, 12), "FRA", 99, T0, 0));
        await Assert.ThrowsAsync<DbUpdateException>(() => other.SaveChangesAsync(TestContext.Current.CancellationToken));
    }

    [Fact(DisplayName = "Postgres: a FOM and an FCM processed at the same time end in one flight row; after the retry the newer one wins")]
    public async Task Concurrent_processing_creates_one_flight()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        long idA, idB;
        await using (var db = PostgresFixture.CreateContext(cs))
        {
            idA = (await ReceiveAsync(db, BcmText("FOM", V, F), T0)).Id;
            idB = (await ReceiveAsync(db, BcmText("FCM", V, F), T0.AddMinutes(1))).Id;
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
        Check.True(failures.All(e => Aero.TextMessageParser.Application.Services.FailureClassifier.IsTransient(e!)), "A lost race is a transient database failure.");
        foreach (var _ in failures)
        {
            await using var db = PostgresFixture.CreateContext(cs);
            foreach (var id in new[] { idA, idB })
                if (!await db.DepartureFlightEvents.AnyAsync(e => e.TextMessageId == id, TestContext.Current.CancellationToken))
                    await ProcessAsync(db, id);
        }

        await using var check = PostgresFixture.CreateContext(cs);
        Check.Equal(1, await check.ParsedDepartureFlights.CountAsync(TestContext.Current.CancellationToken), "One flight row.");
        Check.Equal(2, await check.DepartureFlightEvents.CountAsync(TestContext.Current.CancellationToken), "Both are in the history.");
        Check.Equal(FlightState.Closed, (await check.ParsedDepartureFlights.SingleAsync(TestContext.Current.CancellationToken)).State, "The newer FCM wins.");
    }

    [Fact(DisplayName = "Postgres: the flight and flight event endpoints list, page, filter and acknowledge")]
    public async Task Api_flights_feed_and_acknowledge()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        using var factory = new ApiFactory(removeProcessingService: true, cs);
        using var client = factory.CreateClient();

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TextMessageParserDbContext>();
            await SendAsync(db, BcmText("FOM", V, F), T0);
            await SendAsync(db, BcmText("FCM", V, F), T0.AddHours(1));
            await SendAsync(db, BcmText("FOM", V, ".F/LH401/12NOV/JFK/Y"), T0.AddHours(2));
        }

        var flights = await client.GetFromJsonAsync<List<ParsedFlightResponse>>("/api/parsedflights", TestContext.Current.CancellationToken);
        Check.Equal(2, flights!.Count, "Two flights.");
        Check.SequenceEqual(["JFK"], flights[0].Destinations, "The destinations list is in the response.");
        Check.True(flights[0].NextDestination == "JFK" && flights[0].FinalDestination == "JFK", "Next and final destination in the response.");
        var byDestination = await client.GetFromJsonAsync<List<ParsedFlightResponse>>("/api/parsedflights?destination=jfk", TestContext.Current.CancellationToken);
        Check.Equal(2, byDestination!.Count, "Filter on destination.");
        Check.Equal(0, (await client.GetFromJsonAsync<List<ParsedFlightResponse>>("/api/parsedflights?destination=XXX", TestContext.Current.CancellationToken))!.Count, "No flight to XXX.");
        var closed = await client.GetFromJsonAsync<List<ParsedFlightResponse>>("/api/parsedflights?state=closed", TestContext.Current.CancellationToken);
        Check.SequenceEqual(["400"], closed!.Select(f => f.FlightNumber), "Filter on state.");

        var feed = await client.GetFromJsonAsync<List<FlightEventResponse>>("/api/flightevents", TestContext.Current.CancellationToken);
        Check.SequenceEqual(["FOM", "FCM", "FOM"], feed!.Select(e => e.MessageType), "Events in id order.");
        Check.True(feed!.All(e => e.Destination == "JFK" && e.NextDestination == "JFK" && e.FinalDestination == "JFK" && e.Destinations.SequenceEqual(["JFK"])), "Destination and destinations on the events.");
        var page = await client.GetFromJsonAsync<List<FlightEventResponse>>($"/api/flightevents?afterId={feed![0].Id}&limit=1", TestContext.Current.CancellationToken);
        Check.SequenceEqual([feed![1].Id], page!.Select(e => e.Id), "afterId and limit page forward.");

        var ack = await client.PostAsJsonAsync("/api/flightevents/consumed", new { ids = new[] { feed![0].Id, feed[1].Id } }, TestContext.Current.CancellationToken);
        Check.Equal(2, (await ack.Content.ReadFromJsonAsync<ConsumedResponse>(TestContext.Current.CancellationToken))?.Updated, "Two acknowledged.");
        var after = await client.GetFromJsonAsync<List<FlightEventResponse>>("/api/flightevents", TestContext.Current.CancellationToken);
        Check.Equal(1, after!.Count, "Acknowledged events leave the feed.");
        var bad = await client.PostAsJsonAsync("/api/flightevents/consumed", new { ids = Array.Empty<long>() }, TestContext.Current.CancellationToken);
        Check.Equal(HttpStatusCode.BadRequest, bad.StatusCode, "Empty ids are rejected.");
    }
}
