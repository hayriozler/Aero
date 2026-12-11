namespace Aero.TextMessageParser.Migrations;

/// <summary>
/// SQL of the migration that replaces the ParsedMessages row per message by bags, passengers and bag events. It fills the
/// new TextMessages columns, folds the duplicate texts that were stored before into one row, and converts every
/// ParsedMessages row (with its bag tags and onward flights). The old tables are not touched: a later migration drops them
/// once the data is verified.
/// </summary>
internal static class LegacyParsedMessagesSql
{
    /// <summary>The text normalisation of <c>TextMessageHash.Normalize</c>, in SQL (no transport envelope in legacy rows).</summary>
    private const string _normalizedMessage = """
        regexp_replace(
          regexp_replace(
            regexp_replace(
              regexp_replace(
                regexp_replace("Message", '\r\n|\r', E'\n', 'g'),
                '[ \t\f\v]+', ' ', 'g'),
              ' ?\n ?', E'\n', 'g'),
            '\n{2,}', E'\n', 'g'),
          '^[ \n]+|[ \n]+$', '', 'g')
        """;

    /// <summary>Key of a passenger without PNR, see <c>ParsedPassenger.BuildKey</c>.</summary>
    private const string _passengerKey = """
        'N|' || upper(btrim(pm."PassengerName")) || '|' || pm."AirlineCode" || pm."FlightNumber" || '/' || pm."FlightDate"
        """;

    public static readonly string[] BeforeDedupIndex =
    [
        // 1. TextMessages: message type, last received, hash of the normalised text.
        $"""
        UPDATE messages."TextMessages" SET
            "MessageType" = "Header_Identifier" || COALESCE("Header_SecondaryIdentifier", '') || COALESCE("Header_ChangeOfStatus", ''),
            "LastReceivedAt" = "ReceivedAtUtc",
            "TextHash" = encode(sha256(convert_to({_normalizedMessage}, 'UTF8')), 'hex')
        """,

        // 2. The same text stored more than once: the first copy counts the others, the later copies stay in the log with
        //    a suffixed hash so that the unique index can be built. Nothing is deleted.
        """
        WITH ranked AS (
            SELECT "Id",
                   ROW_NUMBER() OVER w AS rn,
                   COUNT(*) OVER g AS cnt,
                   MAX("ReceivedAtUtc") OVER g AS last_at
            FROM messages."TextMessages"
            WINDOW g AS (PARTITION BY "SenderKey", "MessageType", "TextHash"),
                   w AS (g ORDER BY "ReceivedAtUtc", "Id")
        )
        UPDATE messages."TextMessages" t SET
            "DuplicateCount" = CASE WHEN r.rn = 1 THEN r.cnt - 1 ELSE 0 END,
            "LastReceivedAt" = CASE WHEN r.rn = 1 THEN r.last_at ELSE t."ReceivedAtUtc" END,
            "TextHash" = CASE WHEN r.rn = 1 THEN t."TextHash" ELSE t."TextHash" || '#' || t."Id"::text END
        FROM ranked r WHERE r."Id" = t."Id"
        """,

        """ALTER TABLE messages."TextMessages" ALTER COLUMN "MessageType" DROP DEFAULT""",
        """ALTER TABLE messages."TextMessages" ALTER COLUMN "SenderKey" DROP DEFAULT""",
        """ALTER TABLE messages."TextMessages" ALTER COLUMN "TextHash" DROP DEFAULT""",
        """ALTER TABLE messages."TextMessages" ALTER COLUMN "LastReceivedAt" DROP DEFAULT""",

        // 3. One working row per (parsed message, bag tag); a message without tags (BCM) has one row without tag.
        """
        CREATE TEMP TABLE _legacy_rows AS
        SELECT pm."Id" AS pm_id, bt."BagTag" AS tag,
               ROW_NUMBER() OVER (PARTITION BY pm."Id" ORDER BY bt."Id") AS rn
        FROM messages."ParsedMessages" pm
        LEFT JOIN (SELECT DISTINCT ON ("ParsedMessageId", "BagTag") * FROM messages."ParsedBagTags"
                   ORDER BY "ParsedMessageId", "BagTag", "Id") bt ON bt."ParsedMessageId" = pm."Id"
        """,

        // 4. Passengers: the latest departure message of each passenger (name + flight; legacy rows have no .L).
        $"""
        INSERT INTO messages."ParsedPassengers"
            ("PassengerKey", "PnrAddress", "Name", "AirlineCode", "FlightNumber", "FlightDate", "Status", "SequenceNumber",
             "SecurityNumber", "Class", "ProfileStatus", "SeatNumber", "CreatedAtUtc", "UpdatedAtUtc")
        SELECT DISTINCT ON (k.key) k.key, NULL, pm."PassengerName", pm."AirlineCode", pm."FlightNumber", pm."FlightDate",
               pm."PassengerStatus", pm."PassengerSequenceNumber", pm."PassengerSecurityNumber", pm."PassengerClass",
               pm."PassengerProfileStatus", pm."SeatNumber", pm."CreatedAtUtc", pm."CreatedAtUtc"
        FROM messages."ParsedMessages" pm
        CROSS JOIN LATERAL (SELECT {_passengerKey} AS key) k
        WHERE pm."PassengerName" IS NOT NULL AND btrim(pm."PassengerName") <> ''
          AND pm."MessageType" IN ('BSM', 'BSMCHG', 'BPM')
        ORDER BY k.key, pm."Id" DESC
        """,

        // 5. Bags: one per tag + flight + date. Status and last message from the latest message of any type, the data
        //    (passenger, authorities, weight) from the latest departure message (BSM, BSM CHG, BPM) of that bag.
        $"""
        INSERT INTO messages."ParsedBaggages"
            ("TagNumber", "AirlineCode", "FlightNumber", "FlightDate", "Destination", "SourceIndicator", "SourceAirport",
             "AuthorityToLoad", "AuthorityToTransport", "BagTagStatus", "WeightIndicator", "CheckedBagCount", "CheckedWeight",
             "UncheckedWeight", "WeightUnit", "BagLength", "BagWidth", "BagHeight", "BaggageTypeCode", "Status",
             "StatusChangedAtUtc", "PassengerId", "LastTextMessageId", "LastMessageAtUtc", "LastPartNumber", "CreatedAtUtc",
             "UpdatedAtUtc")
        SELECT l.tag, l."AirlineCode", l."FlightNumber", l."FlightDate",
               COALESCE(d."Destination", l."Destination"), COALESCE(d."SourceIndicator", l."SourceIndicator"),
               COALESCE(d."SourceAirport", l."SourceAirport"),
               d."AuthorityToLoad", d."AuthorityToTransport", d."BagTagStatus", d."WeightIndicator", d."CheckedBagCount",
               d."CheckedWeight", d."UncheckedWeight", d."WeightUnit", d."BagLength", d."BagWidth", d."BagHeight",
               d."BaggageTypeCode",
               CASE l."MessageType" WHEN 'BSMDEL' THEN 'DELETED' WHEN 'BUM' THEN 'UNLOADED' ELSE 'ACTIVE' END,
               tm."ReceivedAtUtc",
               (SELECT p."Id" FROM messages."ParsedPassengers" p WHERE p."PassengerKey" = (
                    SELECT {_passengerKey} FROM messages."ParsedMessages" pm WHERE pm."Id" = d."Id")),
               l."TextMessageId", tm."ReceivedAtUtc", 0, l."CreatedAtUtc", l."CreatedAtUtc"
        FROM (SELECT DISTINCT ON (r.tag, pm."AirlineCode", pm."FlightNumber", pm."FlightDate") r.tag, pm.*
              FROM _legacy_rows r JOIN messages."ParsedMessages" pm ON pm."Id" = r.pm_id
              WHERE r.tag IS NOT NULL
              ORDER BY r.tag, pm."AirlineCode", pm."FlightNumber", pm."FlightDate", pm."Id" DESC) l
        JOIN messages."TextMessages" tm ON tm."Id" = l."TextMessageId"
        LEFT JOIN (SELECT DISTINCT ON (r.tag, pm."AirlineCode", pm."FlightNumber", pm."FlightDate") r.tag, pm.*
                   FROM _legacy_rows r JOIN messages."ParsedMessages" pm ON pm."Id" = r.pm_id
                   WHERE r.tag IS NOT NULL AND pm."MessageType" IN ('BSM', 'BSMCHG', 'BPM')
                   ORDER BY r.tag, pm."AirlineCode", pm."FlightNumber", pm."FlightDate", pm."Id" DESC) d
               ON d.tag = l.tag AND d."AirlineCode" = l."AirlineCode" AND d."FlightNumber" = l."FlightNumber"
              AND d."FlightDate" = l."FlightDate"
        """,

        // 6. Onward flights of the bag: from its latest departure message that had onward flights (a later CHG without .O keeps them).
        """
        INSERT INTO messages."ParsedBaggageOnwards" ("ParsedBaggageId", "AirlineCode", "FlightNumber", "FlightDate", "Destination", "Class")
        SELECT b."Id", o."AirlineCode", o."FlightNumber", o."FlightDate", o."Destination", o."Class"
        FROM messages."ParsedBaggages" b
        CROSS JOIN LATERAL (
            SELECT pm."Id" FROM _legacy_rows r JOIN messages."ParsedMessages" pm ON pm."Id" = r.pm_id
            WHERE r.tag = b."TagNumber" AND pm."AirlineCode" = b."AirlineCode" AND pm."FlightNumber" = b."FlightNumber"
              AND pm."FlightDate" = b."FlightDate" AND pm."MessageType" IN ('BSM', 'BSMCHG', 'BPM')
              AND EXISTS (SELECT 1 FROM messages."ParsedOnwardFlights" ow WHERE ow."ParsedMessageId" = pm."Id")
            ORDER BY pm."Id" DESC LIMIT 1) d
        JOIN messages."ParsedOnwardFlights" o ON o."ParsedMessageId" = d."Id"
        """,

        // 7. Events: one per (message, tag), the history. The event keeps the id of the ParsedMessages row (the first tag),
        //    so consumers that page with afterId or acknowledge ids keep working.
        """
        CREATE TEMP TABLE _legacy_events AS
        SELECT r.rn, pm."Id" AS pm_id, b."Id" AS bag_id, r.tag, pm."MessageType", pm."TextMessageId", tm."ReceivedAtUtc" AS event_time,
               pm."AckRequest", pm."SourceIndicator", pm."SourceAirport", pm."AirlineCode", pm."FlightNumber", pm."FlightDate",
               pm."Destination", pm."CreatedAtUtc", pm."IsConsumed", pm."ConsumedAt",
               jsonb_strip_nulls(jsonb_build_object(
                   'authorityToLoad', pm."AuthorityToLoad",
                   'authorityToTransport', pm."AuthorityToTransport",
                   'bagTagStatus', pm."BagTagStatus",
                   'onwards', COALESCE((SELECT jsonb_agg(jsonb_strip_nulls(jsonb_build_object(
                                   'airlineCode', o."AirlineCode", 'flightNumber', o."FlightNumber", 'flightDate', o."FlightDate",
                                   'destination', o."Destination", 'class', o."Class")) ORDER BY o."Id")
                               FROM messages."ParsedOnwardFlights" o WHERE o."ParsedMessageId" = pm."Id"), '[]'::jsonb),
                   'passenger', CASE WHEN pm."PassengerName" IS NOT NULL OR pm."PassengerStatus" IS NOT NULL THEN
                       jsonb_build_object('status', pm."PassengerStatus", 'name', pm."PassengerName",
                           'sequenceNumber', pm."PassengerSequenceNumber", 'securityNumber', pm."PassengerSecurityNumber",
                           'class', pm."PassengerClass", 'profileStatus', pm."PassengerProfileStatus", 'seatNumber', pm."SeatNumber") END,
                   'weight', CASE WHEN pm."WeightUnit" IS NOT NULL OR pm."WeightIndicator" IS NOT NULL THEN
                       jsonb_build_object('indicator', pm."WeightIndicator", 'checkedBagCount', pm."CheckedBagCount",
                           'checkedWeight', pm."CheckedWeight", 'uncheckedWeight', pm."UncheckedWeight", 'unit', pm."WeightUnit",
                           'length', pm."BagLength", 'width', pm."BagWidth", 'height', pm."BagHeight",
                           'baggageTypeCode', pm."BaggageTypeCode") END
               )) AS data
        FROM _legacy_rows r
        JOIN messages."ParsedMessages" pm ON pm."Id" = r.pm_id
        JOIN messages."TextMessages" tm ON tm."Id" = pm."TextMessageId"
        LEFT JOIN messages."ParsedBaggages" b ON b."TagNumber" = r.tag AND b."AirlineCode" = pm."AirlineCode"
             AND b."FlightNumber" = pm."FlightNumber" AND b."FlightDate" = pm."FlightDate"
        """,

        $"""
        INSERT INTO messages."BaggageEvents"
            ("Id", "ParsedBaggageId", "TagNumber", "MessageType", "TextMessageId", "EventTimeUtc", "PartNumber", "Applied",
             "AckRequest", "SourceIndicator", "SourceAirport", "AirlineCode", "FlightNumber", "FlightDate", "Destination", "Data",
             "CreatedAtUtc", "IsConsumed", "ConsumedAt") OVERRIDING SYSTEM VALUE
        SELECT pm_id, bag_id, tag, "MessageType", "TextMessageId", event_time, 0, true, "AckRequest", "SourceIndicator",
               "SourceAirport", "AirlineCode", "FlightNumber", "FlightDate", "Destination", data, "CreatedAtUtc", "IsConsumed", "ConsumedAt"
        FROM _legacy_events WHERE rn = 1
        """,

        """
        SELECT setval(pg_get_serial_sequence('messages."BaggageEvents"', 'Id'), m)
        FROM (SELECT MAX("Id") AS m FROM messages."BaggageEvents") x WHERE m IS NOT NULL
        """,

        """
        INSERT INTO messages."BaggageEvents"
            ("ParsedBaggageId", "TagNumber", "MessageType", "TextMessageId", "EventTimeUtc", "PartNumber", "Applied",
             "AckRequest", "SourceIndicator", "SourceAirport", "AirlineCode", "FlightNumber", "FlightDate", "Destination", "Data",
             "CreatedAtUtc", "IsConsumed", "ConsumedAt")
        SELECT bag_id, tag, "MessageType", "TextMessageId", event_time, 0, true, "AckRequest", "SourceIndicator",
               "SourceAirport", "AirlineCode", "FlightNumber", "FlightDate", "Destination", data, "CreatedAtUtc", "IsConsumed", "ConsumedAt"
        FROM _legacy_events WHERE rn > 1 ORDER BY pm_id, rn
        """,

        "DROP TABLE _legacy_events",
        "DROP TABLE _legacy_rows",
    ];
}
