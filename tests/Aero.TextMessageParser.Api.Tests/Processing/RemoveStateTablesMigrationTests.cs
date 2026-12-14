using Aero.TextMessageParser.Api.Tests.Infrastructure;
using Aero.TextMessageParser.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using static Aero.TextMessageParser.Api.Tests.Infrastructure.MessagePipeline;
using static Aero.TextMessageParser.Api.Tests.Infrastructure.SampleMessages;

namespace Aero.TextMessageParser.Api.Tests.Processing;

/// <summary>RemoveParsedStateTables on a real PostgreSQL database that holds events written, and not yet published, before it.</summary>
[Trait("Kind", "Postgres")]
public class RemoveStateTablesMigrationTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Task MigrateToAsync(TextMessageParserDbContext db, string suffix) =>
        db.GetService<IMigrator>().MigrateAsync(db.Database.GetMigrations().Single(m => m.EndsWith(suffix, StringComparison.Ordinal)), Ct);

    [Fact(DisplayName = "Migration: unpublished events are published as before (destinations, stale events held back), the state tables are gone, new events carry on")]
    public async Task Unpublished_events_still_publish()
    {
        var cs = await postgres.CreateDatabaseAsync();
        await using var db = PostgresFixture.CreateContext(cs);
        await MigrateToAsync(db, "_BpmFeed");

        // Message 1: a FOM of a two-sector flight, and a BSM. Message 2: stale BSM and stale BPM, on both bag sides.
        // Flight 401 has no destination. The destinations are inserted out of order: Sequence decides.
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO ops."TextMessages" ("Id", "Header_Identifier", "Footer_EndIdentifier", "Message", "Status", "ReceivedAtUtc", "AttemptCount", "MessageType", "SenderKey", "TextHash", "LastReceivedAt", "DuplicateCount", "ProcessingStatus")
            OVERRIDING SYSTEM VALUE VALUES (1001, 'BCM', 'END', 'x', 'PROCESSED', {T0}, 1, 'BCMFOM', 's', 'h1', {T0}, 0, 'PARSED'),
                                           (1002, 'BPM', 'END', 'x', 'PROCESSED', {T0}, 1, 'BPM', 's', 'h2', {T0}, 0, 'PARSED');
            INSERT INTO ops."ParsedDepartureFlights" ("AirlineCode", "FlightNumber", "FlightDate", "FlightDay", "Airport", "State", "StateChangedAtUtc", "LastTextMessageId", "LastMessageAtUtc", "LastPartNumber", "CreatedAtUtc", "UpdatedAtUtc")
            VALUES ('LH', '400', '12NOV', DATE '2026-11-12', 'FRA', 'OPEN', {T0}, 1001, {T0}, 0, {T0}, {T0}),
                   ('LH', '401', '12NOV', DATE '2026-11-12', 'FRA', 'OPEN', {T0}, 1001, {T0}, 0, {T0}, {T0});
            INSERT INTO ops."ParsedDepartureFlightDestinations" ("ParsedDepartureFlightId", "Airport", "Sequence", "TextMessageId", "CreatedAtUtc")
            SELECT "Id", v.airport, v.seq, 1001, {T0} FROM ops."ParsedDepartureFlights", (VALUES ('EWR', 2), ('JFK', 1)) AS v(airport, seq) WHERE "FlightNumber" = '400';
            INSERT INTO ops."DepartureFlightEvents" ("ParsedDepartureFlightId", "MessageType", "TextMessageId", "EventTimeUtc", "PartNumber", "Applied", "AirlineCode", "FlightNumber", "FlightDate", "FlightDay", "Airport", "Destination", "CreatedAtUtc", "IsConsumed")
            SELECT "Id", 'FOM', CASE "FlightNumber" WHEN '400' THEN 1001 ELSE 1002 END, {T0}, 0, true, 'LH', "FlightNumber", '12NOV', DATE '2026-11-12', 'FRA', NULL, {T0}, false
            FROM ops."ParsedDepartureFlights" ORDER BY "FlightNumber";
            INSERT INTO ops."DepartureBaggageEvents" ("TagNumber", "MessageType", "TextMessageId", "EventTimeUtc", "PartNumber", "Applied", "SourceAirport", "AirlineCode", "FlightNumber", "FlightDate", "Data", "CreatedAtUtc", "IsConsumed")
            SELECT v.tag, v.type, v.message, {T0}, 0, v.applied, 'FRA', 'LH', '400', '12NOV', jsonb_build_object(), {T0}, false
            FROM (VALUES ('0220000001', 'BSM', 1001, true), ('0220000002', 'BSM', 1002, false), ('0220000003', 'BPM', 1002, false)) AS v(tag, type, message, applied);
            INSERT INTO ops."ArrivalBaggageEvents" ("TagNumber", "MessageType", "TextMessageId", "EventTimeUtc", "PartNumber", "Applied", "SourceAirport", "AirlineCode", "FlightNumber", "FlightDate", "Data", "CreatedAtUtc", "IsConsumed")
            SELECT v.tag, v.type, 1002, {T0}, 0, false, 'FRA', 'LH', '100', '11NOV', jsonb_build_object(), {T0}, false
            FROM (VALUES ('0220000004', 'BSM'), ('0220000005', 'BPM')) AS v(tag, type);
            """, Ct);

        await db.Database.MigrateAsync(Ct);

        Check.Equal(0, await db.Database.SqlQuery<int>($"""SELECT COUNT(*)::int AS "Value" FROM pg_tables WHERE schemaname = 'ops' AND tablename LIKE 'Parsed%' """).SingleAsync(Ct),
            "All six state tables are gone.");
        var published = await CapturingPublisher.PublishAllAsync(cs);
        var flights = published.Flights;
        Check.True(flights[0] is { NextDestination: "JFK", FinalDestination: "EWR" } && flights[0].Destinations.SequenceEqual(["JFK", "EWR"]), "Destinations of the old flight.");
        Check.True(flights[1] is { NextDestination: null } && flights[1].Destinations.Count == 0, "A flight without destinations.");
        Check.SequenceEqual(["0220000001", "0220000003"], published.Departures.Select(d => d.BagTags[0]), "The stale BSM stays unpublished, the stale BPM is sent.");
        Check.SequenceEqual(["0220000005"], published.Arrivals.Select(a => a.TagNumber), "The same on the arrival side.");
        Check.Equal(2, await db.TextMessages.CountAsync(m => m.ConsumedAt != null, Ct), "Both texts are complete.");

        await SendAsync(db, BcmText("FCM", V, ".F/LH400/12NOV"), T0.AddHours(1));
        Check.SequenceEqual(["JFK", "EWR"], (await CapturingPublisher.PublishAllAsync(cs)).Flights.Single().Destinations, "A new event carries the old destinations on.");
    }
}
