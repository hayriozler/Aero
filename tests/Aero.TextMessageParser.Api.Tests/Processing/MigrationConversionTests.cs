using Aero.TextMessageParser.Api.Tests.Infrastructure;
using Aero.TextMessageParser.Domain;
using Aero.TextMessageParser.Domain.Extensions;
using Aero.TextMessageParser.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using static Aero.TextMessageParser.Api.Tests.Infrastructure.MessagePipeline;
using static Aero.TextMessageParser.Api.Tests.Infrastructure.SampleMessages;

namespace Aero.TextMessageParser.Api.Tests.Processing;

/// <summary>
/// The data migration on a real PostgreSQL database: a database in the state of the first migration, with the rows the old
/// service wrote (one ParsedMessages row per text message, resends included), is migrated to the bag model and then the old
/// tables are dropped.
/// </summary>
[Trait("Kind", "Postgres")]
public class MigrationConversionTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private const string _initial = "20261203113557_InitialCreate";

    /// <summary>
    /// The production model with its tables in the "messages" schema, which is where the database is until MoveSchemaToOps runs.
    /// The conversion test stops at ParsedBaggageModel (the drop migration comes next) and reads the result through this model.
    /// </summary>
    private sealed class PreOpsSchemaContext(DbContextOptions<TextMessageParserDbContext> options) : TextMessageParserDbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            // Same wiring as TestParserDbContext: the base class scans its own assembly only, the subclass lives in this one.
            modelBuilder.ApplyConfigurationsFromAssembly(typeof(TextMessageParserDbContext).Assembly);
            foreach (var type in modelBuilder.Model.GetEntityTypes().Where(e => e.ClrType.Assembly != typeof(TextMessage).Assembly).Select(e => e.ClrType).ToList())
                modelBuilder.Ignore(type);
            modelBuilder.Entity<TextMessage>().Ignore(nameof(TextMessage.ProcessingStatus)).Ignore(nameof(TextMessage.ConsumedAt)).Ignore(nameof(TextMessage.DedupSequence)); // added by later migrations
            // The full flight date is added by a later migration.
            foreach (var entity in modelBuilder.Model.GetEntityTypes().Where(e => e.FindProperty("FlightDay") is not null).Select(e => e.ClrType).ToList())
                modelBuilder.Entity(entity).Ignore("FlightDay");
            // Before MoveSchemaToOps the tables are in the messages schema, and before RenameToDeparture they have no Departure prefix.
            foreach (var entity in modelBuilder.Model.GetEntityTypes().Where(e => e.GetSchema() == "ops"))
            {
                entity.SetSchema("messages");
                entity.SetTableName(entity.GetTableName()!.Replace("Departure", string.Empty));
                foreach (var property in entity.GetProperties())
                    property.SetColumnName(property.GetColumnName().Replace("Departure", string.Empty));
            }
        }
    }

    private static PreOpsSchemaContext CreatePreOpsContext(string connectionString) =>
        new(new DbContextOptionsBuilder<TextMessageParserDbContext>().UseNpgsql(connectionString).Options);

    private static string MigrationEndingWith(TextMessageParserDbContext db, string suffix) =>
        db.Database.GetMigrations().Single(m => m.EndsWith(suffix, StringComparison.Ordinal));

    private static Task MigrateToAsync(TextMessageParserDbContext db, string target) =>
        db.GetService<IMigrator>().MigrateAsync(target, TestContext.Current.CancellationToken);

    private static async Task<long> InsertMessageAsync(TextMessageParserDbContext db, string raw, DateTime receivedAt)
    {
        var (h, f) = raw.GetMessageIdentifier();
        var ids = await db.Database.SqlQuery<long>($"""
            INSERT INTO messages."TextMessages" ("Header_Identifier", "Header_SecondaryIdentifier", "Header_ChangeOfStatus",
                "Footer_EndIdentifier", "Message", "Status", "ReceivedAtUtc", "AttemptCount")
            VALUES ({h.Identifier}, {h.SecondaryIdentifier}, {h.ChangeOfStatus}, {f.EndIdentifier}, {raw}, 'PROCESSED', {receivedAt}, 1)
            RETURNING "Id" AS "Value"
            """).ToListAsync(TestContext.Current.CancellationToken);
        return ids.Single();
    }

    private static async Task InsertParsedAsync(TextMessageParserDbContext db, long textMessageId, string type, string destination,
        string? passenger, string? seat, string[] tags, bool consumed = false, bool onward = false, bool departure = true)
    {
        var ids = await db.Database.SqlQuery<long>($"""
            INSERT INTO messages."ParsedMessages" ("TextMessageId", "MessageType", "AckRequest", "SourceIndicator", "SourceAirport",
                "AirlineCode", "FlightNumber", "FlightDate", "Destination", "AuthorityToLoad", "AuthorityToTransport", "BagTagStatus",
                "PassengerStatus", "PassengerName", "PassengerSequenceNumber", "PassengerClass", "SeatNumber",
                "CreatedAtUtc", "IsConsumed", "ConsumedAt")
            VALUES ({textMessageId}, {type}, NULL, 'L', 'FRA', 'LH', '400', '12NOV', {destination},
                {(departure ? true : (bool?)null)}, {(departure ? false : (bool?)null)}, {(departure ? false : (bool?)null)},
                {(passenger is null ? null : "C")}, {passenger}, {(passenger is null ? null : "001")}, {(passenger is null ? null : "Y")}, {seat},
                {T0}, {consumed}, {(consumed ? T0.AddHours(1) : (DateTime?)null)})
            RETURNING "Id" AS "Value"
            """).ToListAsync(TestContext.Current.CancellationToken);
        var id = ids.Single();
        foreach (var tag in tags)
            await db.Database.ExecuteSqlAsync($"""INSERT INTO messages."ParsedBagTags" ("ParsedMessageId", "BagTag") VALUES ({id}, {tag})""", TestContext.Current.CancellationToken);
        if (onward)
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO messages."ParsedOnwardFlights" ("ParsedMessageId", "AirlineCode", "FlightNumber", "FlightDate", "Destination", "Class")
                VALUES ({id}, 'LH', '410', '13NOV', 'LAX', 'Y')
                """, TestContext.Current.CancellationToken);
    }

    private static async Task SeedLegacyAsync(TextMessageParserDbContext db)
    {
        var bsm = BsmText(V, F, ".N/0220123456002", P, ".S/Y/12A/C/001", ".O/LH410/13NOV/LAX/Y");
        // The same BSM received three times, in other layouts: the old service stored a parsed row for each.
        var m1 = await InsertMessageAsync(db, bsm, T0);
        var m2 = await InsertMessageAsync(db, bsm.Replace("\r\n", "\n").Replace("\n", "\r\n"), T0.AddMinutes(1));
        var m3 = await InsertMessageAsync(db, bsm + "  \n", T0.AddMinutes(2));
        var m4 = await InsertMessageAsync(db, ChgText(V, ".F/LH400/12NOV/LHR/Y", N1, P, ".S/Y/14C/C/001"), T0.AddMinutes(10));
        var m5 = await InsertMessageAsync(db, DelText(V, F, ".N/0220123457001"), T0.AddMinutes(20));
        var m6 = await InsertMessageAsync(db, Build("BUM", null, NativeNewLine, V, F, ".N/0220999999001"), T0.AddMinutes(30));
        var m7 = await InsertMessageAsync(db, BcmText("FOM", V, ".F/LH400/12NOV"), T0.AddMinutes(40));

        string[] two = ["0220123456", "0220123457"];
        await InsertParsedAsync(db, m1, "BSM", "JFK", "JOHN DOE", "12A", two, consumed: true, onward: true);
        await InsertParsedAsync(db, m2, "BSM", "JFK", "JOHN DOE", "12A", two, onward: true);
        await InsertParsedAsync(db, m3, "BSM", "JFK", "JOHN DOE", "12A", two, onward: true);
        await InsertParsedAsync(db, m4, "BSMCHG", "LHR", "JOHN DOE", "14C", ["0220123456"]);
        await InsertParsedAsync(db, m5, "BSMDEL", "JFK", null, null, ["0220123457"], departure: false);
        await InsertParsedAsync(db, m6, "BUM", "JFK", null, null, ["0220999999"], departure: false);
        await InsertParsedAsync(db, m7, "BCMFOM", "JFK", null, null, [], departure: false);
    }

    [Fact(DisplayName = "Migration: ParsedMessages rows become bags, a passenger and events; resent texts are folded; nothing is lost; old tables stay")]
    public async Task Existing_data_is_converted_without_loss()
    {
        var cs = await postgres.CreateDatabaseAsync();
        await using var db = PostgresFixture.CreateContext(cs);
        await MigrateToAsync(db, _initial);
        await SeedLegacyAsync(db);

        await MigrateToAsync(db, MigrationEndingWith(db, "_ParsedBaggageModel"));
        await using var legacy = CreatePreOpsContext(cs);

        // TextMessages: the log is intact (7 rows), the first copy counts the resends, hashes equal the C# hash.
        var messages = await legacy.TextMessages.OrderBy(m => m.Id).ToListAsync(TestContext.Current.CancellationToken);
        Check.Equal(7, messages.Count, "No text message is deleted.");
        Check.Equal(2, messages[0].DuplicateCount, "The first BSM counts the two resends.");
        Check.True(messages[0].LastReceivedAt == T0.AddMinutes(2), "Last receipt of the group.");
        Check.Equal(TextMessageHash.Compute(messages[0].Message, "BSM"), messages[0].TextHash, "SQL hash equals the C# hash.");
        Check.True(messages[1].TextHash == messages[0].TextHash + "#" + messages[1].Id && messages[2].TextHash == messages[0].TextHash + "#" + messages[2].Id,
            "Later legacy copies keep a suffixed hash so the unique index can exist.");
        Check.SequenceEqual(["BSM", "BSM", "BSM", "BSMCHG", "BSMDEL", "BUM", "BCMFOM"], messages.Select(m => m.MessageType), "Message types.");
        Check.True(messages.Skip(3).All(m => m.TextHash == TextMessageHash.Compute(m.Message, m.Header.Identifier)), "Hash of the other messages.");

        // Bags.
        var bags = await legacy.ParsedDepartureBaggages.Include(b => b.Passenger).Include(b => b.Onwards).OrderBy(b => b.TagNumber).ToListAsync(TestContext.Current.CancellationToken);
        Check.SequenceEqual(["0220123456", "0220123457", "0220999999"], bags.Select(b => b.TagNumber), "One bag per tag, not per message.");
        Check.SequenceEqual([BaggageStatus.Active, BaggageStatus.Deleted, BaggageStatus.Unloaded], bags.Select(b => b.Status), "Status of the latest message.");
        Check.Equal("LHR", bags[0].Destination, "The CHG destination wins.");
        Check.Equal("14C", bags[0].Passenger?.SeatNumber, "The CHG seat wins.");
        Check.Equal("JOHN DOE", bags[1].Passenger?.Name, "A deleted bag keeps the data of its last BSM.");
        Check.True(bags[1].AuthorityToLoad == true, "Authority from the BSM.");
        Check.True(bags[2].PassengerId is null, "A BUM-only bag has no passenger.");
        Check.SequenceEqual([1, 1, 0], bags.Select(b => b.Onwards.Count), "Onward flights survive a later CHG without .O.");
        Check.True(bags[0].LastTextMessageId == messages[3].Id, "LastTextMessageId is the latest message of the bag.");
        Check.Equal(1, await legacy.ParsedPassengers.CountAsync(TestContext.Current.CancellationToken), "One passenger for the many rows.");

        // Events: one per (message, tag), the first tag keeps the id of the old row.
        var events = await legacy.DepartureBaggageEvents.OrderBy(e => e.Id).ToListAsync(TestContext.Current.CancellationToken);
        Check.Equal(10, events.Count, "3 BSM x 2 tags + CHG + DEL + BUM + BCM.");
        Check.SequenceEqual([1L, 2, 3, 4, 5, 6, 7], events.Take(7).Select(e => e.Id), "Ids of the old rows are kept for the first tag.");
        Check.True(events[0].IsConsumed && events[0].ConsumedAt == T0.AddHours(1), "Consumed state is kept.");
        Check.True(events.Where(e => e.TextMessageId != messages[0].Id).All(e => !e.IsConsumed), "Unconsumed rows stay unconsumed, so consumers still get them.");
        Check.True(events[6].TagNumber is null && events[6].ParsedDepartureBaggageId is null && events[6].MessageType == "BCMFOM", "The BCM has an event without a bag.");
        var data = events[0].ReadData();
        Check.True(data.Passenger?.Name == "JOHN DOE" && data.Passenger.SeatNumber == "12A" && data.Onwards.Count == 1 && data.AuthorityToLoad == true,
            "The event data carries the passenger, the onward flight and the authority of the old row.");

        // The old tables are untouched.
        Check.Equal(7, await legacy.Database.SqlQuery<int>($"""SELECT COUNT(*)::int AS "Value" FROM messages."ParsedMessages" """).SingleAsync(TestContext.Current.CancellationToken), "Old rows stay until the drop migration.");

        // New rows after the conversion: the event sequence continues after the kept ids. The pipeline needs the latest schema.
        await db.Database.MigrateAsync(TestContext.Current.CancellationToken);
        await SendAsync(db, BsmText(V, F, ".N/0220555555001", P), T0.AddDays(1));
        Check.True((await db.DepartureBaggageEvents.MaxAsync(e => e.Id, TestContext.Current.CancellationToken)) > 10, "New events get ids after the converted ones.");
    }

    [Fact(DisplayName = "Migration: the drop migration removes the old tables after the conversion, and refuses when an old row has no event")]
    public async Task Legacy_tables_are_dropped_only_when_the_conversion_is_complete()
    {
        var cs = await postgres.CreateDatabaseAsync();
        await using var db = PostgresFixture.CreateContext(cs);
        await MigrateToAsync(db, _initial);
        await SeedLegacyAsync(db);
        await MigrateToAsync(db, MigrationEndingWith(db, "_ParsedBaggageModel"));

        // Break the conversion: the BCM row loses its event.
        await db.Database.ExecuteSqlAsync($"""DELETE FROM messages."BaggageEvents" WHERE "MessageType" = 'BCMFOM'""", TestContext.Current.CancellationToken);
        var refused = await Assert.ThrowsAnyAsync<Exception>(() => MigrateToAsync(db, MigrationEndingWith(db, "_DropLegacyParsedMessages")));
        Check.True(refused.ToString().Contains("Cannot drop ParsedMessages"), "The drop migration names the gap: " + refused.Message);
        Check.True(await TableExistsAsync(db, "ParsedMessages"), "Nothing is dropped when the check fails (the migration is transactional).");

        // Repair it and drop.
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO messages."BaggageEvents" ("MessageType", "TextMessageId", "EventTimeUtc", "PartNumber", "Applied", "SourceAirport",
                "AirlineCode", "FlightNumber", "FlightDate", "Data", "CreatedAtUtc", "IsConsumed")
            SELECT 'BCMFOM', "TextMessageId", {T0}, 0, true, 'FRA', 'LH', '400', '12NOV', jsonb_build_object(), {T0}, false
            FROM messages."ParsedMessages" WHERE "MessageType" = 'BCMFOM'
            """, TestContext.Current.CancellationToken);
        await db.Database.MigrateAsync(TestContext.Current.CancellationToken);

        Check.True(!await TableExistsAsync(db, "ParsedMessages") && !await TableExistsAsync(db, "ParsedBagTags") && !await TableExistsAsync(db, "ParsedOnwardFlights"),
            "The old tables are gone.");
        Check.Equal(3, await db.ParsedDepartureBaggages.CountAsync(TestContext.Current.CancellationToken), "The new data is intact.");
        Check.True(!(await db.Database.GetPendingMigrationsAsync(TestContext.Current.CancellationToken)).Any(), "All migrations applied.");
    }

    [Fact(DisplayName = "Migration: RenameToDeparture keeps the rows, renames tables, columns, keys, indexes and sequences, and Down renames back")]
    public async Task Rename_to_departure_keeps_data_and_leaves_no_old_names()
    {
        var cs = await postgres.CreateDatabaseAsync();
        await using var db = PostgresFixture.CreateContext(cs);
        await MigrateToAsync(db, MigrationEndingWith(db, "_ParsedFlightDestinations"));

        // Rows in every table that is renamed, written with the old names.
        var ct = TestContext.Current.CancellationToken;
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO ops."TextMessages" ("Header_Identifier", "Footer_EndIdentifier", "Message", "Status", "ReceivedAtUtc", "AttemptCount", "MessageType", "SenderKey", "TextHash", "LastReceivedAt", "DuplicateCount")
            VALUES ('BSM', 'END', 'x', 'PROCESSED', {T0}, 1, 'BSM', 's', 'h', {T0}, 0);
            INSERT INTO ops."ParsedBaggages" ("TagNumber", "AirlineCode", "FlightNumber", "FlightDate", "Status", "StatusChangedAtUtc", "LastTextMessageId", "LastMessageAtUtc", "LastPartNumber", "CreatedAtUtc", "UpdatedAtUtc")
            SELECT '0220123456', 'LH', '400', '12NOV', 'ACTIVE', {T0}, "Id", {T0}, 0, {T0}, {T0} FROM ops."TextMessages";
            INSERT INTO ops."ParsedBaggageOnwards" ("ParsedBaggageId", "AirlineCode", "FlightNumber", "FlightDate", "Destination") SELECT "Id", 'LH', '410', '13NOV', 'LAX' FROM ops."ParsedBaggages";
            INSERT INTO ops."BaggageEvents" ("ParsedBaggageId", "TagNumber", "MessageType", "TextMessageId", "EventTimeUtc", "PartNumber", "Applied", "SourceAirport", "AirlineCode", "FlightNumber", "FlightDate", "Data", "CreatedAtUtc", "IsConsumed")
            SELECT b."Id", b."TagNumber", 'BSM', b."LastTextMessageId", {T0}, 0, true, 'FRA', 'LH', '400', '12NOV', jsonb_build_object(), {T0}, false FROM ops."ParsedBaggages" b;
            INSERT INTO ops."ParsedFlights" ("AirlineCode", "FlightNumber", "FlightDate", "Airport", "State", "StateChangedAtUtc", "LastTextMessageId", "LastMessageAtUtc", "LastPartNumber", "CreatedAtUtc", "UpdatedAtUtc")
            SELECT 'LH', '400', '12NOV', 'FRA', 'OPEN', {T0}, "Id", {T0}, 0, {T0}, {T0} FROM ops."TextMessages";
            INSERT INTO ops."ParsedFlightDestinations" ("ParsedFlightId", "Airport", "Sequence", "TextMessageId", "CreatedAtUtc") SELECT "Id", 'JFK', 1, "LastTextMessageId", {T0} FROM ops."ParsedFlights";
            INSERT INTO ops."FlightEvents" ("ParsedFlightId", "MessageType", "TextMessageId", "EventTimeUtc", "PartNumber", "Applied", "AirlineCode", "FlightNumber", "FlightDate", "Airport", "CreatedAtUtc", "IsConsumed")
            SELECT f."Id", 'FOM', f."LastTextMessageId", {T0}, 0, true, 'LH', '400', '12NOV', 'FRA', {T0}, false FROM ops."ParsedFlights" f
            """, ct);

        await db.Database.MigrateAsync(ct);

        Check.Equal(1, await db.ParsedDepartureBaggages.CountAsync(ct), "The bag survived the rename.");
        Check.Equal(1, await db.DepartureBaggageEvents.CountAsync(e => e.ParsedDepartureBaggageId != null, ct), "The bag event still points at its bag.");
        Check.Equal(1, await db.ParsedDepartureBaggages.Include(b => b.Onwards).SelectMany(b => b.Onwards).CountAsync(ct), "The onward flight survived.");
        Check.Equal(1, await db.ParsedDepartureFlights.Include(f => f.Destinations).SelectMany(f => f.Destinations).CountAsync(ct), "The destination survived.");
        Check.Equal(1, await db.DepartureFlightEvents.CountAsync(e => e.ParsedDepartureFlightId != null, ct), "The flight event still points at its flight.");

        var oldNames = await db.Database.SqlQuery<string>($"""
            SELECT name AS "Value" FROM (
                SELECT c.relname AS name FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = 'ops'
                UNION SELECT conname FROM pg_constraint k JOIN pg_namespace n ON n.oid = k.connamespace WHERE n.nspname = 'ops'
                UNION SELECT a.attname FROM pg_attribute a JOIN pg_class c ON c.oid = a.attrelid JOIN pg_namespace n ON n.oid = c.relnamespace
                      WHERE n.nspname = 'ops' AND c.relkind = 'r' AND a.attnum > 0 AND NOT a.attisdropped) x
            WHERE name ~ '(^|_)(ParsedFlight|ParsedBaggage|FlightEvent|BaggageEvent)'
            ORDER BY 1
            """).ToListAsync(ct);
        Check.True(oldNames.Count == 0, "No table, column, index, key or sequence keeps an old name: " + string.Join(", ", oldNames));

        // New rows get ids from the renamed sequence, which continues after the existing row.
        await SendAsync(db, BsmText(V, F, ".N/0220555555001", P), T0.AddMinutes(5));
        Check.Equal(2, await db.ParsedDepartureBaggages.CountAsync(ct), "The pipeline writes to the renamed tables.");

        await MigrateToAsync(db, MigrationEndingWith(db, "_ParsedFlightDestinations"));
        Check.Equal(1, await db.Database.SqlQuery<int>($"""SELECT COUNT(*)::int AS "Value" FROM ops."ParsedFlights" """).SingleAsync(ct), "Down renames back and keeps the rows.");
    }

    [Fact(DisplayName = "Migration: TextMessageDuplicateWindow keeps stored texts matching, and Down restores one row per text without losing rows")]
    public async Task Duplicate_window_migration_up_and_down()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await using var db = PostgresFixture.CreateContext(cs);
        var ct = TestContext.Current.CancellationToken;
        var raw = BsmText(V, F, N1, P);
        var previous = db.Database.GetMigrations().TakeWhile(m => !m.EndsWith("_TextMessageDuplicateWindow", StringComparison.Ordinal)).Last();
        var first = await ReceiveAsync(db, raw, T0);

        // Down with one row per text, then Up again: the stored row is still found.
        await MigrateToAsync(db, previous);
        await db.Database.MigrateAsync(ct);
        db.ChangeTracker.Clear();
        Check.True((await ReceiveAsync(db, raw, T0.AddMinutes(1))).Id == first.Id, "A resend after the upgrade is found.");

        var again = await ReceiveAsync(db, raw, T0.AddYears(1));
        Check.True(!again.IsDuplicate, "New after the window.");

        await MigrateToAsync(db, previous);
        var rows = await db.Database
            .SqlQuery<string>($"""SELECT "Id" || ':' || "TextHash" AS "Value" FROM ops."TextMessages" ORDER BY "Id" """)
            .ToListAsync(ct);
        var (header, _) = raw.GetMessageIdentifier();
        var hash = TextMessageHash.Compute(raw, header.Identifier);
        Check.SequenceEqual([$"{first.Id}:{hash}#{first.Id}", $"{again.Id}:{hash}"], rows, "Both rows stay, the newest keeps the plain hash.");
    }

    [Fact(DisplayName = "Migration: a fresh database migrates to the latest version and the model matches (no pending model changes)")]
    public async Task Fresh_database_matches_the_model()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await using var db = PostgresFixture.CreateContext(cs);
        Check.True(!db.Database.HasPendingModelChanges(), "The migrations describe the model.");
        await SendAsync(db, BsmText(V, F, N1, P), T0);
        Check.Equal(1, await db.ParsedDepartureBaggages.CountAsync(TestContext.Current.CancellationToken), "The pipeline works on the migrated schema.");
    }

    private static async Task<bool> TableExistsAsync(TextMessageParserDbContext db, string table) =>
        await db.Database.SqlQuery<bool>($"""SELECT to_regclass({QualifiedName(table)}) IS NOT NULL AS "Value" """).SingleAsync(TestContext.Current.CancellationToken);

    private static string QualifiedName(string table) => "messages.\"" + table + "\"";
}
