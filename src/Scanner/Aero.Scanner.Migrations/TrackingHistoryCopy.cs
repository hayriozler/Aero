using Aero.Scanner.Domain.Aggregates.Bags;
using Aero.Scanner.Domain.Aggregates.Tracking;
using Aero.Scanner.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Aero.Scanner.Migrations;

/// <summary>
/// Copies the old bag history (ops.DepartureBagEvents and ops.ArrivalBagEvents) into ops.BagTrackingEvents, and leaves the old tables as
/// they are. Runs after the migrations on every start and copies only the rows that are not copied yet, so what is written to the old
/// tables after one run is picked up by the next.
/// </summary>
/// <remarks>
/// A copied row is recognised by its event uid, made from the table and the old id. A message row gets the source key the live recorder
/// uses (<see cref="BagTrackingEvent.MessageSourceKey"/>); old rows that would share one get ":2", ":3" and so on, and a row whose fact
/// was already recorded live is left out. A flight number that may have been cut (see <see cref="FlightNumberRepair"/>) is not copied:
/// events are never changed, so the wrong number would stay.
/// </remarks>
public sealed class TrackingHistoryCopy(AeroScanDataContext db)
{
    private const int _batchSize = 100_000;
    private const int _commandTimeoutSeconds = 600;

    /// <summary>Returns the number of events added. <paramref name="stationCode"/> is the airport of the tenant.</summary>
    public async Task<int> RunAsync(string stationCode, CancellationToken ct, int batchSize = _batchSize)
    {
        db.Database.SetCommandTimeout(_commandTimeoutSeconds);
        return await CopyAsync(_departures, await db.DepartureBagEventSet.MaxAsync(e => (long?)e.Id, ct), stationCode, batchSize, ct)
            + await CopyAsync(_arrivals, await db.ArrivalBagEventSet.MaxAsync(e => (long?)e.Id, ct), stationCode, batchSize, ct);
    }

    // One statement for each range of old ids, each its own transaction.
    private async Task<int> CopyAsync(string source, long? lastId, string stationCode, int batchSize, CancellationToken ct)
    {
        var sql = source + _insert;
        var copied = 0;
        for (long after = 0; after < (lastId ?? 0); after += batchSize)
            copied += await db.Database.ExecuteSqlRawAsync(sql, [after, after + batchSize, stationCode], ct);
        return copied;
    }

    private const string _departures = """
        WITH old AS (
            SELECT e."Id", md5('legacy:dep:' || e."Id")::uuid AS "EventUid", 'legacy:dep:' || e."Id" AS "RowKey", 'Departure' AS "Direction",
                'Offloaded' AS "UnloadType",
                e."EventId", e."Description", e."MessageId", e."DeviceId", e."UserName", e."EventTime", b."TagNumber",
                b."Id" AS "DepartureBagId", NULL::bigint AS "ArrivalBagId", f."Id" AS "DepartureFlightId", NULL::integer AS "ArrivalFlightId",
                f."AirlineCode", f."FlightNumber", f."FlightLocalDate", f."HandlingCompanyCode"
            FROM ops."DepartureBagEvents" e
            JOIN ops."DepartureBags" b ON b."Id" = e."BagId"
            LEFT JOIN ops."DepartureFlightPassengers" p ON p."Id" = b."FlightPassengerId"
            LEFT JOIN ops."DepartureFlights" f ON f."Id" = p."FlightId"
            WHERE e."Id" > {0} AND e."Id" <= {1}
        ),

        """;

    private const string _arrivals = """
        WITH old AS (
            SELECT e."Id", md5('legacy:arr:' || e."Id")::uuid AS "EventUid", 'legacy:arr:' || e."Id" AS "RowKey", 'Arrival' AS "Direction",
                'UnloadedFromAircraft' AS "UnloadType",
                e."EventId", e."Description", e."MessageId", e."DeviceId", e."UserName", e."EventTime", b."TagNumber",
                NULL::bigint AS "DepartureBagId", b."Id" AS "ArrivalBagId", NULL::integer AS "DepartureFlightId", f."Id" AS "ArrivalFlightId",
                f."AirlineCode", f."FlightNumber", f."FlightLocalDate", f."HandlingCompanyCode"
            FROM ops."ArrivalBagEvents" e
            JOIN ops."ArrivalBags" b ON b."Id" = e."BagId"
            LEFT JOIN ops."ArrivalFlightPassengers" p ON p."Id" = b."FlightPassengerId"
            LEFT JOIN ops."ArrivalFlights" f ON f."Id" = p."FlightId"
            WHERE e."Id" > {0} AND e."Id" <= {1}
        ),

        """;

    // {2} is the station code.
    private const string _insert = $$$"""
        mapped AS (
            SELECT o.*,
                CASE o."EventId"
                    WHEN '{{{DepartureBag.LoadEventId}}}' THEN 'LoadedOnAircraft'
                    WHEN '{{{DepartureBag.ForceLoadEventId}}}' THEN 'LoadedOnAircraft'
                    WHEN '{{{DepartureBag.UnloadEventId}}}' THEN o."UnloadType"
                    WHEN '{{{DepartureBag.BsmEventId}}}' THEN 'BsmReceived'
                    WHEN '{{{DepartureBag.BsmChangeEventId}}}' THEN 'BsmChanged'
                    WHEN '{{{DepartureBag.BsmDeleteEventId}}}' THEN 'BsmDeleted'
                    WHEN '{{{DepartureBag.BumEventId}}}' THEN 'UnloadRequested'
                    ELSE 'Seen'
                END AS "EventType",
                CASE
                    WHEN o."EventId" IN ('{{{DepartureBag.LoadEventId}}}', '{{{DepartureBag.ForceLoadEventId}}}', '{{{DepartureBag.UnloadEventId}}}') THEN 'Scan'
                    WHEN o."EventId" IN ('{{{DepartureBag.BsmEventId}}}', '{{{DepartureBag.BsmChangeEventId}}}', '{{{DepartureBag.BsmDeleteEventId}}}') THEN 'Bsm'
                    WHEN o."EventId" = '{{{DepartureBag.BumEventId}}}' THEN 'Bum'
                    ELSE 'System'
                END AS "Source"
            FROM old o
            WHERE NOT EXISTS (SELECT 1 FROM ops."BagTrackingEvents" t WHERE t."EventUid" = o."EventUid")
        ),
        keyed AS (
            SELECT m.*,
                CASE WHEN m."Source" IN ('Bsm', 'Bum') AND m."MessageId" IS NOT NULL
                    THEN m."MessageId" || ':' || m."TagNumber" || ':' || m."EventType"
                        || COALESCE(':D' || m."DepartureFlightId", ':A' || m."ArrivalFlightId", '')
                END AS "MessageKey"
            FROM mapped m
        ),
        numbered AS (
            SELECT k.*,
                row_number() OVER (PARTITION BY k."Source", k."MessageKey" ORDER BY k."EventTime", k."Id")
                + (SELECT count(*) FROM ops."BagTrackingEvents" t
                   WHERE t."TagNumber" = k."TagNumber" AND t."TextMessageId" = k."MessageId" AND t."Source" = k."Source"
                       AND (t."SourceKey" = k."MessageKey" OR starts_with(t."SourceKey", k."MessageKey" || ':'))) AS "Twin"
            FROM keyed k
        )
        INSERT INTO ops."BagTrackingEvents" (
            "EventUid", "Source", "SourceKey", "Origin", "TagNumber", "Direction", "DepartureBagId", "ArrivalBagId",
            "DepartureFlightId", "ArrivalFlightId", "AirlineCode", "FlightNumber", "FlightDate", "HandlingCompanyCode", "StationCode",
            "EventType", "ResultCode", "ReasonCode", "OccurredAtUtc", "RecordedAtUtc", "TimeQuality", "HandheldTerminalId", "UserName",
            "TextMessageId")
        SELECT n."EventUid", n."Source",
            CASE
                WHEN n."MessageKey" IS NULL THEN n."RowKey"
                WHEN n."Twin" = 1 THEN n."MessageKey"
                ELSE n."MessageKey" || ':' || n."Twin"
            END,
            'Legacy', n."TagNumber", n."Direction", n."DepartureBagId", n."ArrivalBagId",
            n."DepartureFlightId", n."ArrivalFlightId", n."AirlineCode",
            CASE
                WHEN length(n."FlightNumber"::text) >= 5 AND upper(n."FlightNumber"::text) !~ '^[0-9]+[A-Z]?$'
                    AND starts_with(upper(n."FlightNumber"::text), upper(n."AirlineCode"::text)) THEN NULL
                ELSE n."FlightNumber"
            END,
            n."FlightLocalDate", n."HandlingCompanyCode", {2},
            n."EventType",
            CASE WHEN n."EventId" = '{{{DepartureBag.ForceLoadEventId}}}' THEN '{{{BagTrackingEvent.ForcedResult}}}' END,
            CASE
                WHEN n."EventId" = '{{{DepartureBag.ForceLoadEventId}}}' THEN n."Description"
                WHEN n."EventType" = 'Seen' THEN n."EventId"
            END,
            n."EventTime", n."EventTime", 'ReceiptOnly', n."DeviceId", n."UserName", n."MessageId"
        FROM numbered n
        WHERE n."MessageKey" IS NULL OR NOT EXISTS (
            SELECT 1 FROM ops."BagTrackingEvents" t
            WHERE t."Source" = n."Source" AND t."SourceKey" = n."MessageKey" AND t."Origin" <> 'Legacy')
        ON CONFLICT DO NOTHING
        """;
}
