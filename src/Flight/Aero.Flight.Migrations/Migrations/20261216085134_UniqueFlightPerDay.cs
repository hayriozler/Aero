using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aero.Flight.Migrations.Migrations;

/// <summary>
/// One flight number per direction and day at the station, whatever the airline code. FlightDate becomes the station day of
/// STA/STD (it was the UTC day); only that column is rewritten, by SQL: no events and no audit rows. Flights that would
/// share a number and day stop the migration with a list, and nothing is changed.
/// </summary>
public partial class _20261216085134_UniqueFlightPerDay : Migration
{
    // The zone of Display.TimeZone, else UTC, as FlightDay resolves it.
    private const string _declareZone = """
    SELECT "Value" INTO zone FROM ops."AeroConfiguration" WHERE "ConfigurationName" = 'Display.TimeZone';
    IF zone IS NULL OR NOT EXISTS (SELECT 1 FROM pg_timezone_names WHERE name = zone) THEN
        zone := 'UTC';
    END IF;
""";

    private const string _stopOnDuplicates = $$"""
DO $$
DECLARE
    zone text;
    duplicates text;
BEGIN
    -- Nobody writes a flight between this check and the new index.
    LOCK TABLE ops."ArrivalFlight", ops."DepartureFlight" IN EXCLUSIVE MODE;
{{_declareZone}}
    SELECT string_agg(line, E'\n' ORDER BY line) INTO duplicates FROM (
        SELECT format('arrival %s on %s: %s', upper(replace("FlightNumber", ' ', '')), ("Sta" AT TIME ZONE zone)::date,
                   string_agg(format('id %s "%s" airline %s at %s status %s', "Id", "FlightNumber", "AirlineCode", to_char("Sta" AT TIME ZONE zone, 'HH24:MI'), "StatusCode"), '; ' ORDER BY "Id")) AS line
        FROM ops."ArrivalFlight"
        GROUP BY upper(replace("FlightNumber", ' ', '')), ("Sta" AT TIME ZONE zone)::date
        HAVING count(*) > 1
        UNION ALL
        SELECT format('departure %s on %s: %s', upper(replace("FlightNumber", ' ', '')), ("Std" AT TIME ZONE zone)::date,
                   string_agg(format('id %s "%s" airline %s at %s status %s', "Id", "FlightNumber", "AirlineCode", to_char("Std" AT TIME ZONE zone, 'HH24:MI'), "StatusCode"), '; ' ORDER BY "Id")) AS line
        FROM ops."DepartureFlight"
        GROUP BY upper(replace("FlightNumber", ' ', '')), ("Std" AT TIME ZONE zone)::date
        HAVING count(*) > 1
    ) AS found;

    IF duplicates IS NOT NULL THEN
        RAISE EXCEPTION USING ERRCODE = 'unique_violation',
            MESSAGE = format(E'Duplicate flights exist (day in %s). Nothing was changed. Remove the extra flights and run the migration again:\n%s', zone, duplicates);
    END IF;
END
$$;
""";

    private const string _setStationDates = $$"""
DO $$
DECLARE
    zone text;
BEGIN
{{_declareZone}}
    UPDATE ops."ArrivalFlight" SET "FlightDate" = ("Sta" AT TIME ZONE zone)::date
    WHERE "FlightDate" <> ("Sta" AT TIME ZONE zone)::date;
    UPDATE ops."DepartureFlight" SET "FlightDate" = ("Std" AT TIME ZONE zone)::date
    WHERE "FlightDate" <> ("Std" AT TIME ZONE zone)::date;
END
$$;
""";

    private static readonly string[] _tables = ["ArrivalFlight", "DepartureFlight"];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(_stopOnDuplicates);

        // The old index is checked row by row, so it goes before the dates move.
        foreach (var table in _tables)
            migrationBuilder.DropIndex(name: $"IX_{table}_AirlineCode_FlightNumber_FlightDate", schema: "ops", table: table);

        migrationBuilder.Sql(_setStationDates);

        foreach (var table in _tables)
        {
            migrationBuilder.CreateIndex(name: $"IX_{table}_FlightNumber_FlightDate", schema: "ops", table: table,
                columns: ["FlightNumber", "FlightDate"]);
            // An expression index, which the EF model cannot describe.
            migrationBuilder.Sql($"""
                CREATE UNIQUE INDEX "UX_{table}_Number_FlightDate" ON ops."{table}" (upper(replace("FlightNumber", ' ', '')), "FlightDate");
                """);
        }
    }

    // The old UTC dates are not restored.
    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        foreach (var table in _tables)
        {
            migrationBuilder.Sql($"""DROP INDEX ops."UX_{table}_Number_FlightDate";""");
            migrationBuilder.DropIndex(name: $"IX_{table}_FlightNumber_FlightDate", schema: "ops", table: table);
            migrationBuilder.CreateIndex(name: $"IX_{table}_AirlineCode_FlightNumber_FlightDate", schema: "ops", table: table,
                columns: ["AirlineCode", "FlightNumber", "FlightDate"], unique: true);
        }
    }
}
