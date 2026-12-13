using Aero.TextMessageParser.Api.Tests.Infrastructure;
using Aero.TextMessageParser.Domain;
using Aero.TextMessageParser.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using static Aero.TextMessageParser.Api.Tests.Infrastructure.MessagePipeline;
using static Aero.TextMessageParser.Api.Tests.Infrastructure.SampleMessages;

namespace Aero.TextMessageParser.Api.Tests.Processing;

/// <summary>The ParsedFlightDay migration on a real PostgreSQL database that holds rows written before it.</summary>
[Trait("Kind", "Postgres")]
public class FlightDayMigrationTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Task MigrateToAsync(TextMessageParserDbContext db, string suffix) =>
        db.GetService<IMigrator>().MigrateAsync(db.Database.GetMigrations().Single(m => m.EndsWith(suffix, StringComparison.Ordinal)), Ct);

    /// <summary>A database at the migration before ParsedFlightDay, with a session time zone far from UTC: the dates must not depend on it.</summary>
    private async Task<string> CreateOldDatabaseAsync()
    {
        var cs = new NpgsqlConnectionStringBuilder(await postgres.CreateDatabaseAsync()) { Timezone = "Pacific/Kiritimati" }.ConnectionString;
        await using var db = PostgresFixture.CreateContext(cs);
        await MigrateToAsync(db, "_TextMessageProcessingStatus");
        return cs;
    }

    [Fact(DisplayName = "Migration: the SQL backfill gives the same date as FlightDateResolver for every ddMMM, several receipt times and unreadable text")]
    public async Task Sql_backfill_equals_the_resolver()
    {
        var cs = await CreateOldDatabaseAsync();
        await using var db = PostgresFixture.CreateContext(cs);

        DateTime[] received =
        [
            new(2024, 7, 1, 12, 0, 0, DateTimeKind.Utc), new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), T0,
            new(2026, 12, 31, 23, 59, 59, DateTimeKind.Utc), new(2027, 3, 1, 10, 0, 0, DateTimeKind.Utc),
            new(2027, 7, 2, 23, 30, 0, DateTimeKind.Utc), new(2028, 2, 29, 12, 0, 0, DateTimeKind.Utc),
            new(2028, 7, 2, 0, 0, 0, DateTimeKind.Utc), new(2030, 3, 1, 0, 0, 0, DateTimeKind.Utc)
        ];
        string[] texts =
        [
            .. Enumerable.Range(0, 366).Select(i => new DateOnly(2028, 1, 1).AddDays(i))
                .Select(d => $"{d.Day:D2}{Consts.ValidMonths[d.Month - 1]}"),
            "", "1NOV", "00JAN", "32JAN", "31APR", "12XXX", "12nov", "AANOV"
        ];
        var cases = received.SelectMany(at => texts.Select(text => (Text: text, At: at))).ToList();
        var tags = cases.Select((_, i) => $"{i:D10}").ToArray();
        var dates = cases.Select(c => c.Text).ToArray();
        var times = cases.Select(c => c.At).ToArray();
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO ops."ParsedDepartureBaggages" ("TagNumber", "AirlineCode", "FlightNumber", "FlightDate", "Status", "StatusChangedAtUtc", "LastTextMessageId", "LastMessageAtUtc", "LastPartNumber", "CreatedAtUtc", "UpdatedAtUtc")
            SELECT v.tag, 'LH', '400', v.day, 'ACTIVE', v.at, 1, v.at, 0, v.at, v.at FROM unnest({tags}, {dates}, {times}) AS v(tag, day, at)
            """, Ct);

        await db.Database.MigrateAsync(Ct);

        var rows = await db.ParsedDepartureBaggages.AsNoTracking().ToListAsync(Ct);
        Check.Equal(cases.Count, rows.Count, "Every row is kept.");
        var wrong = rows.Where(b => b.FlightDay != FlightDateResolver.Resolve(b.FlightDate, b.CreatedAtUtc))
            .Select(b => $"'{b.FlightDate}' at {b.CreatedAtUtc:O}: SQL {b.FlightDay:O}").Take(10).ToList();
        Check.True(wrong.Count == 0, "SQL and C# differ: " + string.Join("; ", wrong));
    }

    private static async Task SeedAsync(TextMessageParserDbContext db)
    {
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO ops."TextMessages" ("Id", "Header_Identifier", "Footer_EndIdentifier", "Message", "Status", "ReceivedAtUtc", "AttemptCount", "MessageType", "SenderKey", "TextHash", "LastReceivedAt", "DuplicateCount", "ProcessingStatus")
            OVERRIDING SYSTEM VALUE VALUES (1000, 'BSM', 'END', 'x', 'PROCESSED', {T0}, 1, 'BSM', 's', 'h', {T0}, 0, 'PARSED');
            INSERT INTO ops."ParsedPassengers" ("PassengerKey", "PnrAddress", "Name", "AirlineCode", "FlightNumber", "FlightDate", "CreatedAtUtc", "UpdatedAtUtc") VALUES
              ('N|JOHN DOE|LH400/12NOV', NULL, 'JOHN DOE', 'LH', '400', '12NOV', {T0}, {T0}),
              ('P|ABC123|JANE DOE|LH400/12NOV', 'ABC123', 'JANE DOE', 'LH', '400', '12NOV', {T0}, {T0}),
              ('N|NO DATE|/', NULL, 'NO DATE', '', '', '', {T0}, {T0});
            INSERT INTO ops."ParsedDepartureBaggages" ("TagNumber", "AirlineCode", "FlightNumber", "FlightDate", "Status", "StatusChangedAtUtc", "PassengerId", "LastTextMessageId", "LastMessageAtUtc", "LastPartNumber", "CreatedAtUtc", "UpdatedAtUtc")
              SELECT '0220123456', 'LH', '400', '12NOV', 'ACTIVE', {T0}, "Id", 1000, {T0}, 0, {T0}, {T0} FROM ops."ParsedPassengers" WHERE "Name" = 'JOHN DOE';
            INSERT INTO ops."ParsedDepartureBaggageOnwards" ("ParsedDepartureBaggageId", "AirlineCode", "FlightNumber", "FlightDate", "Destination")
              SELECT "Id", 'LH', '410', '13NOV', 'LAX' FROM ops."ParsedDepartureBaggages";
            INSERT INTO ops."DepartureBaggageEvents" ("ParsedDepartureBaggageId", "TagNumber", "MessageType", "TextMessageId", "EventTimeUtc", "PartNumber", "Applied", "SourceAirport", "AirlineCode", "FlightNumber", "FlightDate", "Data", "CreatedAtUtc", "IsConsumed")
              SELECT "Id", "TagNumber", 'BSM', 1000, {T0}, 0, true, 'FRA', 'LH', '400', '12NOV', jsonb_build_object(), {T0}, false FROM ops."ParsedDepartureBaggages";
            INSERT INTO ops."ParsedArrivalBaggages" ("TagNumber", "AirlineCode", "FlightNumber", "FlightDate", "Status", "StatusChangedAtUtc", "LastTextMessageId", "LastMessageAtUtc", "LastPartNumber", "CreatedAtUtc", "UpdatedAtUtc")
              VALUES ('0220123457', 'LH', '100', '11NOV', 'ACTIVE', {T0}, 1000, {T0}, 0, {T0}, {T0});
            INSERT INTO ops."ArrivalBaggageEvents" ("TagNumber", "MessageType", "TextMessageId", "EventTimeUtc", "PartNumber", "Applied", "SourceAirport", "AirlineCode", "FlightNumber", "FlightDate", "Data", "CreatedAtUtc", "IsConsumed")
              VALUES ('0220123457', 'BSM', 1000, {T0}, 0, true, 'FRA', 'LH', '100', '11NOV', jsonb_build_object(), {T0}, false);
            INSERT INTO ops."ParsedDepartureFlights" ("AirlineCode", "FlightNumber", "FlightDate", "Airport", "State", "StateChangedAtUtc", "LastTextMessageId", "LastMessageAtUtc", "LastPartNumber", "CreatedAtUtc", "UpdatedAtUtc")
              VALUES ('LH', '400', '12NOV', 'FRA', 'OPEN', {T0}, 1000, {T0}, 0, {T0}, {T0});
            INSERT INTO ops."DepartureFlightEvents" ("MessageType", "TextMessageId", "EventTimeUtc", "PartNumber", "Applied", "AirlineCode", "FlightNumber", "FlightDate", "Airport", "CreatedAtUtc", "IsConsumed")
              VALUES ('FOM', 1000, {T0}, 0, true, 'LH', '400', '12NOV', 'FRA', {T0}, false);
            """, Ct);
    }

    private static Task<List<string>> PassengerKeysAsync(TextMessageParserDbContext db) =>
        db.Database.SqlQuery<string>($"""SELECT "PassengerKey" AS "Value" FROM ops."ParsedPassengers" ORDER BY "Id" """).ToListAsync(Ct);

    [Fact(DisplayName = "Migration: old rows of every table get their full date, passenger keys are rewritten, new messages find the old rows, and Down restores the keys")]
    public async Task Old_rows_are_filled_and_still_found()
    {
        var cs = await CreateOldDatabaseAsync();
        await using var db = PostgresFixture.CreateContext(cs);
        await SeedAsync(db);

        await db.Database.MigrateAsync(Ct);

        var day = new DateOnly(2026, 11, 12);
        var inboundDay = new DateOnly(2026, 11, 11);
        Check.True((await db.ParsedDepartureBaggages.AsNoTracking().Include(b => b.Onwards).SingleAsync(Ct)) is { } bag
            && bag.FlightDay == day && bag.Onwards.Single().FlightDay == new DateOnly(2026, 11, 13), "Departure bag and onward flight.");
        Check.True((await db.DepartureBaggageEvents.AsNoTracking().SingleAsync(Ct)).FlightDay == day, "Departure event.");
        Check.True((await db.ParsedArrivalBaggages.AsNoTracking().SingleAsync(Ct)).FlightDay == inboundDay, "Arrival bag.");
        Check.True((await db.ArrivalBaggageEvents.AsNoTracking().SingleAsync(Ct)).FlightDay == inboundDay, "Arrival event.");
        Check.True((await db.ParsedDepartureFlights.AsNoTracking().SingleAsync(Ct)).FlightDay == day, "Flight.");
        Check.True((await db.DepartureFlightEvents.AsNoTracking().SingleAsync(Ct)).FlightDay == day, "Flight event.");
        var passengers = await db.ParsedPassengers.AsNoTracking().OrderBy(p => p.Id).ToListAsync(Ct);
        Check.SequenceEqual([day, day, null], passengers.Select(p => p.FlightDay), "Passengers; no date stays empty.");
        Check.SequenceEqual(["N|JOHN DOE|LH400/2026-11-12", "P|ABC123|JANE DOE|LH400/2026-11-12", "N|NO DATE|/"], passengers.Select(p => p.PassengerKey), "Keys.");
        Check.SequenceEqual(
            passengers.Select(p => ParsedPassenger.BuildKey(p.PnrAddress, p.Name, p.AirlineCode, p.FlightNumber, p.FlightDate, p.FlightDay)),
            passengers.Select(p => p.PassengerKey), "The rewritten keys are the ones the code builds.");
        Check.Equal(0, await db.Database.SqlQuery<int>($"""SELECT COUNT(*)::int AS "Value" FROM pg_proc WHERE proname = 'resolve_flight_day' """).SingleAsync(Ct),
            "The backfill function is dropped.");

        await SendAsync(db, BsmText(V, F, N1, P), T0.AddMinutes(5));
        await SendAsync(db, BsmText(".V/1XFRA", ".I/LH100/11NOV/JFK/Y", N2), T0.AddMinutes(5));
        await SendAsync(db, BcmText("FCM", V, F), T0.AddMinutes(5));
        Check.Equal(1, await db.ParsedDepartureBaggages.CountAsync(Ct), "The migrated bag is updated, not added again.");
        Check.Equal(3, await db.ParsedPassengers.CountAsync(Ct), "The migrated passenger is reused.");
        Check.Equal(1, await db.ParsedArrivalBaggages.CountAsync(Ct), "Arrival bag.");
        Check.Equal(FlightState.Closed, (await db.ParsedDepartureFlights.AsNoTracking().SingleAsync(Ct)).State, "The migrated flight is closed.");

        await MigrateToAsync(db, "_TextMessageProcessingStatus");
        Check.SequenceEqual(["N|JOHN DOE|LH400/12NOV", "P|ABC123|JANE DOE|LH400/12NOV", "N|NO DATE|/"], await PassengerKeysAsync(db), "Down restores the keys.");
    }
}
