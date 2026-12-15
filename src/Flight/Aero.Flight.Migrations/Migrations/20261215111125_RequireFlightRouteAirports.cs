using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aero.Flight.Migrations.Migrations;

/// <summary>
/// Both route airports of a flight are required. A missing one takes the value of the other
/// (arrivals: origin and previous airport; departures: final destination and next airport).
/// A row with both missing stops the migration with a message that names the tables.
/// </summary>
public partial class _20261215111125_RequireFlightRouteAirports : Migration
{
    private static readonly (string Table, string First, string Second)[] Routes =
    [
        ("ArrivalFlight", "OriginAirportCode", "PreviousAirportCode"),
        ("SeasonalFlightScheduleArrivalFlight", "OriginAirportCode", "PreviousAirportCode"),
        ("DepartureFlight", "DestinationAirportCode", "NextAirportCode"),
        ("SeasonalFlightScheduleDepartureFlight", "DestinationAirportCode", "NextAirportCode"),
    ];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        foreach (var (table, first, second) in Routes)
        {
            migrationBuilder.Sql($"""
                UPDATE ops."{table}" SET "{first}" = btrim("{second}")
                WHERE btrim(coalesce("{first}", '')) = '' AND btrim(coalesce("{second}", '')) <> '';
                UPDATE ops."{table}" SET "{second}" = btrim("{first}")
                WHERE btrim(coalesce("{second}", '')) = '' AND btrim(coalesce("{first}", '')) <> '';
                """);
        }

        var counts = string.Join("\n    UNION ALL ", Routes.Select(r =>
            $"SELECT '{r.Table}' AS t, count(*) AS n FROM ops.\"{r.Table}\" WHERE btrim(coalesce(\"{r.First}\", '')) = '' AND btrim(coalesce(\"{r.Second}\", '')) = ''"));
        migrationBuilder.Sql($$"""
            DO $guard$
            DECLARE missing text;
            BEGIN
                SELECT string_agg(t || ': ' || n, ', ') INTO missing FROM (
                    {{counts}}
                ) x WHERE n > 0;
                IF missing IS NOT NULL THEN
                    RAISE EXCEPTION 'Cannot require the route airports, flights with neither airport remain (%). Give each one an origin or previous airport (arrivals) or a final destination or next airport (departures).', missing;
                END IF;
            END $guard$;
            """);

        // The earlier routing migration added these columns with an empty-string default; a flight must always give its airports.
        foreach (var (table, first, second) in Routes)
        {
            migrationBuilder.Sql($"""ALTER TABLE ops."{table}" ALTER COLUMN "{first}" DROP DEFAULT, ALTER COLUMN "{second}" DROP DEFAULT;""");
        }
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
    }
}
