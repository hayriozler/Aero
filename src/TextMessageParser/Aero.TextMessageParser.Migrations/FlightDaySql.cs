namespace Aero.TextMessageParser.Migrations;

/// <summary>
/// SQL of the ParsedFlightDay migration: fills the new FlightDay columns from the ddMMM text and the time the row was
/// created, with the rule of <c>FlightDateResolver</c> (nearest to that date of year - 1, year and year + 1, the later one on a
/// tie, null when unreadable), and puts the full date in the passenger keys (see <c>ParsedPassenger.BuildKey</c>).
/// The function exists only while the migration runs.
/// </summary>
internal static class FlightDaySql
{
    private const string _createFunction = """
        CREATE FUNCTION ops.resolve_flight_day(flight_date text, received_at timestamptz) RETURNS date
        LANGUAGE sql IMMUTABLE AS $fn$
            SELECT c.day
            FROM (
                SELECT CASE WHEN p.d BETWEEN 1 AND EXTRACT(DAY FROM make_date(y.year, p.m, 1) + INTERVAL '1 month - 1 day')::int
                            THEN make_date(y.year, p.m, p.d) END AS day,
                       p.received
                FROM (SELECT substr(flight_date, 1, 2)::int AS d,
                             array_position(ARRAY['JAN', 'FEB', 'MAR', 'APR', 'MAY', 'JUN', 'JUL', 'AUG', 'SEP', 'OCT', 'NOV', 'DEC'],
                                            substr(flight_date, 3, 3)) AS m,
                             (received_at AT TIME ZONE 'UTC')::date AS received
                      WHERE flight_date ~ '^[0-9]{2}(JAN|FEB|MAR|APR|MAY|JUN|JUL|AUG|SEP|OCT|NOV|DEC)$') p
                CROSS JOIN LATERAL generate_series(EXTRACT(YEAR FROM p.received)::int - 1,
                                                   EXTRACT(YEAR FROM p.received)::int + 1) AS y(year)
            ) c
            WHERE c.day IS NOT NULL
            ORDER BY abs(c.day - c.received), c.day DESC
            LIMIT 1
        $fn$
        """;

    private static string Fill(string table) =>
        $"""UPDATE ops."{table}" SET "FlightDay" = ops.resolve_flight_day("FlightDate", "CreatedAtUtc")""";

    public static readonly string[] Backfill =
    [
        _createFunction,

        Fill("ParsedDepartureBaggages"),
        Fill("DepartureBaggageEvents"),
        Fill("ParsedArrivalBaggages"),
        Fill("ArrivalBaggageEvents"),
        Fill("ParsedDepartureFlights"),
        Fill("DepartureFlightEvents"),
        Fill("ParsedPassengers"),

        // An onward flight has no time of its own: the one of its bag is used.
        """
        UPDATE ops."ParsedDepartureBaggageOnwards" o SET "FlightDay" = ops.resolve_flight_day(o."FlightDate", b."CreatedAtUtc")
        FROM ops."ParsedDepartureBaggages" b
        WHERE b."Id" = o."ParsedDepartureBaggageId"
        """,

        // The key ends in the flight date: ddMMM becomes yyyy-MM-dd. A key without a full date stays as it is.
        """
        UPDATE ops."ParsedPassengers"
        SET "PassengerKey" = left("PassengerKey", length("PassengerKey") - length("FlightDate")) || to_char("FlightDay", 'YYYY-MM-DD')
        WHERE "FlightDay" IS NOT NULL
        """,

        "DROP FUNCTION ops.resolve_flight_day(text, timestamptz)",
    ];

    /// <summary>
    /// Down: the passenger keys go back to ddMMM. When the database holds the same passenger, bag or flight a year apart, the
    /// old unique indexes cannot be built and the whole step back fails without changing anything.
    /// </summary>
    public const string RestorePassengerKeys = """
        UPDATE ops."ParsedPassengers"
        SET "PassengerKey" = left("PassengerKey", length("PassengerKey") - length('YYYY-MM-DD')) || "FlightDate"
        WHERE "FlightDay" IS NOT NULL
        """;
}
